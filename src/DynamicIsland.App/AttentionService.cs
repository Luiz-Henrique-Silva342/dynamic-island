using System.Windows.Interop;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland.App;

/// <summary>
/// Avisa quando um app chama sem mandar notificação ao Windows: pelo contador de não lidas ou
/// piscando na barra de tarefas. Use sempre na thread da interface.
/// </summary>
/// <param name="knownId">Identificador já conhecido de um app com este nome, para valer a mesma regra.</param>
internal sealed class AttentionService(
    Func<string, AppRule> ruleFor,
    Func<string, bool> shouldShow,
    Func<string, string?> knownId,
    BadgeStore badges) : IDisposable
{
    private const int IconPixels = 80;
    private const int FlashCode = 0x8006;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly AttentionTracker _tracker = new();
    private readonly SortedDictionary<string, string> _seenApps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AttentionApp?> _packagedApps = [];
    private readonly Dictionary<string, ImageSource?> _icons = [];
    private HwndSource? _listener;
    private uint _shellMessage;

    public event Action<IslandNotice, ImageSource?>? Noticed;

    /// <summary>Os contadores de todos os apps, por identificador, a cada leitura.</summary>
    public event Action<IReadOnlyDictionary<string, int>>? BadgesRead;

    public IReadOnlyDictionary<string, string> SeenApps => _seenApps;

    public void Toasted(string appName) => _tracker.Toasted(appName, DateTimeOffset.UtcNow);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        ListenToTaskbar();
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                ReadBadges(await Task.Run(badges.Read, cancellationToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // O banco pode estar ocupado; sem ele, o piscar da barra de tarefas continua valendo.
                ErrorLog.WriteOnce(ex);
            }

            foreach (var signal in _tracker.TakeDue(DateTimeOffset.UtcNow))
            {
                await AnnounceAsync(signal);
            }

            await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing
                | ConfigureAwaitOptions.ContinueOnCapturedContext);
        }
    }

    public void Dispose() => _listener?.Dispose();

    // Uma janela que nunca aparece, só para receber os recados da barra de tarefas.
    private void ListenToTaskbar()
    {
        _listener = new HwndSource(new HwndSourceParameters("DynamicIsland.Attention") { WindowStyle = 0 });
        _shellMessage = NativeMethods.ListenToShell(_listener.Handle);
        _listener.AddHook(OnMessage);
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if ((uint)message == _shellMessage && (int)wParam == FlashCode)
        {
            try
            {
                OnFlashed(lParam);
            }
            catch (Exception ex)
            {
                ErrorLog.WriteOnce(ex);
            }
        }

        return 0;
    }

    private void OnFlashed(nint window)
    {
        if (AppIdentity.OfWindow(window) is { } app)
        {
            _tracker.Flashed(app with { Id = knownId(app.Name) ?? app.Id }, window, DateTimeOffset.UtcNow);
        }
    }

    private void ReadBadges(Dictionary<string, int> current)
    {
        BadgesRead?.Invoke(current);
        var byApp = new Dictionary<AttentionApp, int>();
        foreach (var (id, unread) in current)
        {
            if (!_packagedApps.TryGetValue(id, out var app))
            {
                _packagedApps[id] = app = AppIdentity.OfPackagedApp(id);
            }

            if (app is not null)
            {
                byApp[app] = unread;
            }
        }

        _tracker.BadgesRead(byApp, DateTimeOffset.UtcNow);
    }

    private async Task AnnounceAsync(AttentionSignal signal)
    {
        var app = signal.App;
        _seenApps[app.Id] = app.Name;

        // Quem está com o app na frente já viu.
        if (!shouldShow(app.Id) || AppIdentity.OfWindow(NativeMethods.GetForegroundWindow())?.Name == app.Name)
        {
            return;
        }

        if (!_icons.TryGetValue(app.Id, out var icon))
        {
            _icons[app.Id] = icon = await AppIdentity.LoadIconAsync(app.Id, IconPixels);
        }

        // A regra pode ter mudado enquanto o ícone carregava.
        if (shouldShow(app.Id))
        {
            Noticed?.Invoke(
                new IslandNotice(
                    app.Name, signal.Text, Glyphs.Bell, app.Name, app.Id,
                    IsPriority: ruleFor(app.Id) == AppRule.Priority, Window: signal.Window),
                icon);
        }
    }
}
