using System.IO;
using System.IO.Pipes;

namespace DynamicIsland.App;

/// <summary>
/// Atende conexões de outros programas deste PC, quantas vierem. Só processos do mesmo
/// usuário do Windows conseguem se conectar.
/// </summary>
internal static class PipeListener
{
    /// <param name="serve">Atende uma conexão e a fecha no fim. Não deve lançar exceções.</param>
    public static async Task RunAsync(
        string pipeName,
        PipeDirection direction,
        Func<NamedPipeServerStream, CancellationToken, Task> serve,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var pipe = new NamedPipeServerStream(
                pipeName,
                direction,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.WaitForConnectionAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                await pipe.DisposeAsync();
                return;
            }
            catch (IOException ex)
            {
                // O outro lado desistiu antes de a conexão terminar.
                ErrorLog.WriteOnce(ex);
                await pipe.DisposeAsync();
                continue;
            }

            _ = serve(pipe, cancellationToken);
        }
    }
}
