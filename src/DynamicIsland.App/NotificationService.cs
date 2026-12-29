using System.Windows.Media;
using DynamicIsland.Core;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace DynamicIsland.App;

/// <summary>
/// Lê a central de notificações do Windows. O evento de mudança só existe para apps
/// empacotados, então a lista é consultada em intervalos. Use sempre na thread da interface.
/// </summary>
internal sealed class NotificationService(Func<string, AppRule> ruleFor, Func<string, bool> shouldShow)
{
    private const int IconPixels = 80;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly NotificationTracker _tracker = new();
    private readonly HashSet<NotificationKey> _describedNotifications = [];
    private readonly SortedDictionary<string, string> _seenApps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ImageSource?> _icons = [];

    public event Action<IslandNotice, ImageSource?>? Arrived;

    /// <summary>Chegou uma notificação deste app, mesmo que a ilha não vá mostrá-la.</summary>
    public event Action<string>? Received;

    /// <summary>Nome de cada app que já notificou, por identificador.</summary>
    public IReadOnlyDictionary<string, string> SeenApps => _seenApps;

    /// <returns>Falso se o Windows não permitir a leitura das notificações.</returns>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        var listener = UserNotificationListener.Current;
        if (await listener.RequestAccessAsync() != UserNotificationListenerAccessStatus.Allowed)
        {
            return false;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await PollAsync(listener);
            }
            catch (Exception ex)
            {
                // O serviço do Windows pode reiniciar; a próxima consulta tenta de novo.
                ErrorLog.WriteOnce(ex);
            }

            await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing
                | ConfigureAwaitOptions.ContinueOnCapturedContext);
        }

        return true;
    }

    private async Task PollAsync(UserNotificationListener listener)
    {
        var current = new Dictionary<NotificationKey, UserNotification>();
        foreach (var item in await listener.GetNotificationsAsync(NotificationKinds.Toast))
        {
            current[new NotificationKey(item.Id, item.CreationTime)] = item;
        }

        // Consultar o app de cada notificação é a parte cara, então só acontece uma vez por notificação.
        foreach (var key in current.Keys.Where(_describedNotifications.Add))
        {
            RememberApp(current[key]);
        }

        foreach (var key in _tracker.FindNew(current.Keys))
        {
            try
            {
                await AnnounceAsync(current[key]);
            }
            catch (Exception ex)
            {
                // Uma notificação removida no meio da leitura não pode levar junto as outras novas.
                ErrorLog.WriteOnce(ex);
            }
        }
    }

    private void RememberApp(UserNotification item)
    {
        var (id, name, _) = AppOf(item);
        if (id.Length > 0)
        {
            _seenApps[id] = name;
        }
    }

    private async Task AnnounceAsync(UserNotification item)
    {
        var (appId, appName, info) = AppOf(item);
        Received?.Invoke(appName);
        if (!shouldShow(appId))
        {
            return;
        }

        // Primeira linha é o título; o resto, inclusive o site de origem no navegador, é o corpo.
        var lines = item.Notification.Visual
            .GetBinding(KnownNotificationBindings.ToastGeneric)?
            .GetTextElements()
            .Select(element => element.Text.Trim())
            .Where(text => text.Length > 0)
            .ToList() ?? [];

        var notice = new IslandNotice(
            Title: lines.FirstOrDefault() ?? appName,
            Body: string.Join(" · ", lines.Skip(1)),
            Glyph: Glyphs.Bell,
            AppName: appName,
            AppId: appId,
            IsPriority: ruleFor(appId) == AppRule.Priority);

        var icon = await IconOfAsync(appId, info);

        // O modo silencioso pode ter sido ligado enquanto o ícone carregava.
        if (shouldShow(appId))
        {
            Arrived?.Invoke(notice, icon);
        }
    }

    private async Task<ImageSource?> IconOfAsync(string appId, AppInfo? info)
    {
        if (!_icons.TryGetValue(appId, out var icon))
        {
            icon = info is null ? null : await WinRtImage.LoadAsync(LogoOf(info), IconPixels);
            _icons[appId] = icon;
        }

        return icon;
    }

    private static Windows.Storage.Streams.RandomAccessStreamReference? LogoOf(AppInfo info)
    {
        try
        {
            return info.DisplayInfo.GetLogo(new Size(IconPixels, IconPixels));
        }
        catch (Exception ex)
        {
            ErrorLog.WriteOnce(ex);
            return null;
        }
    }

    // O app pode ter sido desinstalado depois de notificar, e aí o Windows falha ao descrevê-lo.
    private static (string Id, string Name, AppInfo? Info) AppOf(UserNotification item)
    {
        try
        {
            var info = item.AppInfo;
            return (info.AppUserModelId, info.DisplayInfo.DisplayName, info);
        }
        catch (Exception ex)
        {
            ErrorLog.WriteOnce(ex);
            return ("", "Windows", null);
        }
    }
}
