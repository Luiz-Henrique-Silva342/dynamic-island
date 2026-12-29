using System.IO.Pipes;
using System.Text;
using DynamicIsland.Core;

namespace DynamicIsland.Cli;

/// <summary>Conta à ilha o andamento de um comando. Sem a ilha, o comando roda do mesmo jeito.</summary>
internal sealed class IslandConnection : IAsyncDisposable
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(300);

    // Uma ilha travada não pode segurar o terminal.
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(1);

    private readonly NamedPipeClientStream _pipe = new(
        ".", CommandProtocol.PipeName, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    public async Task<bool> TryConnectAsync()
    {
        try
        {
            await _pipe.ConnectAsync(ConnectTimeout, CancellationToken.None);
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public async Task SendAsync(CommandMessage message)
    {
        using var timeout = new CancellationTokenSource(SendTimeout);
        try
        {
            await _pipe.WriteAsync(Encoding.UTF8.GetBytes(message.ToJson() + "\n"), timeout.Token);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or InvalidOperationException)
        {
            // A ilha fechou no meio; o comando não depende dela.
        }
    }

    public ValueTask DisposeAsync() => _pipe.DisposeAsync();
}
