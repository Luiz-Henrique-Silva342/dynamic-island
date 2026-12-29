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
    // O WhatsApp instalado no PC entra como mais um navegador; os de verdade começam em 1.
    private const int DesktopConnection = 0;
    private const string WhatsAppDesktop = "5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App";

    private readonly SiteBoard _board = new();
    private readonly Dictionary<int, Stream> _connections = [];
    private int _lastConnection;
    private int? _desktopUnread;

    public event Action<ImmutableList<SiteStatus>>? Changed;

    /// <summary>A lista completa de downloads de uma conexão, ou nulo quando ela termina.</summary>
    public event Action<int, ImmutableList<JobReport>?>? DownloadsChanged;

    public Task RunAsync(CancellationToken cancellationToken) =>
        PipeListener.RunAsync(SiteProtocol.PipeName, PipeDirection.InOut, ServeAsync, cancellationToken);

    /// <summary>Atualiza o WhatsApp instalado no PC com o contador da barra de tarefas.</summary>
    public void UpdateDesktop(IReadOnlyDictionary<string, int> badges)
    {
        int? unread = badges.TryGetValue(WhatsAppDesktop, out var count) ? count : null;
        if (unread == _desktopUnread)
        {
            return;
        }

        _desktopUnread = unread;
        if (unread is { } value)
        {
            _board.Update(DesktopConnection, [new SiteStatus(Site.All.Single(site => site.Id == "whatsapp"), value)]);
        }
        else
        {
            _board.Remove(DesktopConnection);
        }

        Changed?.Invoke(_board.Merged());
    }

    /// <summary>Mostra a aba do site no navegador ou, se as mensagens estiverem nele, o app do PC.</summary>
    public Task OpenAsync(string siteId)
    {
        switch (_board.ConnectionFor(siteId))
        {
            case DesktopConnection:
                AppLauncher.TryOpen(WhatsAppDesktop);
                return Task.CompletedTask;
            case { } connection:
                return SendAsync(connection, SiteProtocol.OpenCommand(siteId));
            default:
                return Task.CompletedTask;
        }
    }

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
