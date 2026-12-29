using System.Collections.Immutable;
using System.IO;
using System.IO.Pipes;
using System.Text;
using DynamicIsland.Core;

namespace DynamicIsland.App;

/// <summary>
/// Recebe os contadores e os downloads que a extensão envia, um canal por navegador.
/// Use sempre na thread da interface.
/// </summary>
internal sealed class SiteService
{
    private readonly SiteBoard _board = new();
    private readonly Dictionary<int, Stream> _connections = [];
    private int _lastConnection;

    public event Action<ImmutableList<SiteStatus>>? Changed;

    /// <summary>A lista completa de downloads de uma conexão, ou nulo quando ela termina.</summary>
    public event Action<int, ImmutableList<JobReport>?>? DownloadsChanged;

    public Task RunAsync(CancellationToken cancellationToken) =>
        PipeListener.RunAsync(SiteProtocol.PipeName, PipeDirection.InOut, ServeAsync, cancellationToken);

    /// <summary>Pede ao navegador que mostre a aba do site.</summary>
    public Task OpenAsync(string siteId) =>
        _board.ConnectionFor(siteId) is { } connection
            ? SendAsync(connection, SiteProtocol.OpenCommand(siteId))
            : Task.CompletedTask;

    /// <summary>Pede ao navegador que mostre o arquivo baixado na pasta.</summary>
    public Task ShowDownloadAsync(int connection, int downloadId) =>
        SendAsync(connection, DownloadProtocol.ShowCommand(downloadId));

    private async Task SendAsync(int connection, string command)
    {
        if (!_connections.TryGetValue(connection, out var pipe))
        {
            return;
        }

        // O Windows só deixa o navegador vir para a frente se o app que recebeu o clique permitir.
        NativeMethods.AllowAnyProcessToTakeForeground();
        try
        {
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(command + "\n"));
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            ErrorLog.WriteOnce(ex);
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        var connection = ++_lastConnection;
        _connections[connection] = pipe;
        try
        {
            using var reader = new StreamReader(pipe, Encoding.UTF8);
            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                if (SiteProtocol.Parse(line) is { } sites)
                {
                    _board.Update(connection, sites);
                    Changed?.Invoke(_board.Merged());
                }

                if (DownloadProtocol.Parse(line) is { } downloads)
                {
                    DownloadsChanged?.Invoke(connection, downloads);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // A ilha está fechando.
        }
        catch (Exception ex)
        {
            ErrorLog.WriteOnce(ex);
        }
        finally
        {
            _connections.Remove(connection);
            _board.Remove(connection);
            await pipe.DisposeAsync();
        }

        if (!cancellationToken.IsCancellationRequested)
        {
            Changed?.Invoke(_board.Merged());
            DownloadsChanged?.Invoke(connection, null);
        }
    }
}
