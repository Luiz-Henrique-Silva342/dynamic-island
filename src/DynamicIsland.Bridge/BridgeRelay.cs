using System.IO.Pipes;
using System.Text;
using DynamicIsland.Core;

namespace DynamicIsland.Bridge;

internal sealed class BridgeRelay(Stream input, Stream output)
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private readonly CancellationTokenSource _browserClosed = new();
    private readonly SemaphoreSlim _changed = new(0, 1);
    private volatile string? _latest;

    public async Task RunAsync()
    {
        var reading = ReadBrowserAsync();
        while (!_browserClosed.IsCancellationRequested)
        {
            try
            {
                await ServeIslandAsync(_browserClosed.Token);
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
            {
                // A ilha está fechada ou acabou de fechar; tenta de novo adiante.
            }
            catch (OperationCanceledException)
            {
                break;
            }

            await Task.Delay(RetryDelay, _browserClosed.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        await reading;
    }

    private async Task ReadBrowserAsync()
    {
        try
        {
            while (await NativeMessage.ReadAsync(input, CancellationToken.None) is { } json)
            {
                // Cada mensagem é o estado completo, então só a mais recente importa.
                _latest = json.ReplaceLineEndings(" ");
                SignalChange();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            // O Chrome mostra o stderr no próprio log.
            await Console.Error.WriteLineAsync(ex.Message);
        }
        finally
        {
            await _browserClosed.CancelAsync();
        }
    }

    private void SignalChange()
    {
        // Só esta thread libera o semáforo, então a verificação não corre com outra.
        if (_changed.CurrentCount == 0)
        {
            _changed.Release();
        }
    }

    private async Task ServeIslandAsync(CancellationToken browserClosed)
    {
        await using var pipe = new NamedPipeClientStream(
            ".", SiteProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

        // Uma tentativa por vez: esperar aqui manteria o processador ocupado.
        await pipe.ConnectAsync(TimeSpan.Zero, browserClosed);

        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(browserClosed);
        var tasks = new[] { SendStatusAsync(pipe, stopping.Token), ForwardCommandsAsync(pipe, stopping.Token) };
        var finished = await Task.WhenAny(tasks);
        await stopping.CancelAsync();
        await Task.WhenAll(tasks).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await finished;
    }

    private async Task SendStatusAsync(Stream pipe, CancellationToken cancellationToken)
    {
        while (true)
        {
            if (_latest is { } json)
            {
                await pipe.WriteAsync(Encoding.UTF8.GetBytes(json + "\n"), cancellationToken);
            }

            await _changed.WaitAsync(cancellationToken);
        }
    }

    private async Task ForwardCommandsAsync(Stream pipe, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
        while (await reader.ReadLineAsync(cancellationToken) is { } command)
        {
            await NativeMessage.WriteAsync(output, command, cancellationToken);
        }
    }
}
