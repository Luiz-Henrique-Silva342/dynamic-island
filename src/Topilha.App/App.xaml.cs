using System.Collections.Immutable;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Topilha.Core;
using WinForms = System.Windows.Forms.Application;

namespace Topilha.App;

public partial class App : Application
{
    private readonly CancellationTokenSource _stopping = new();
    private readonly SettingsStore _settingsStore = new(AppPaths.Settings);
    private IslandSettings _settings = IslandSettings.Default;
    private Mutex? _singleInstance;
    private EventWaitHandle? _exitSignal;
    private IslandWindow? _island;
    private NotificationService? _notifications;
    private MediaService? _media;
    private SiteService? _sites;
    private DeviceService? _devices;
    private AttentionService? _attention;
    private TrayIcon? _tray;
    private SettingsWindow? _settingsWindow;
    private (MediaSnapshot? Snapshot, ImageSource? Art) _currentMedia;
    private ImmutableList<SiteStatus> _currentSites = [];
    private ImmutableList<Job> _currentJobs = [];
    private ImmutableList<SensorUse> _currentSensors = [];
    private bool _isClosing;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            CloseWithError(args.Exception);
        };

        // Os cliques no menu da bandeja passam pelo WinForms, que tem o próprio tratamento de erros.
        WinForms.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException);
        WinForms.ThreadException += (_, args) => CloseWithError(args.Exception);

        _singleInstance = new Mutex(initiallyOwned: true, @"Local\Topilha", out var isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }

        // O instalador usa este sinal para fechar a ilha antes de trocar os arquivos.
        _exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Topilha.Exit");
        ThreadPool.RegisterWaitForSingleObject(
            _exitSignal, (_, _) => Dispatcher.BeginInvoke(() => Shutdown()), null, Timeout.Infinite, executeOnlyOnce: true);

        var island = _island = new IslandWindow();
        island.Show();
        LoadSettings(island);
        island.MoveTo(_settings.Position ?? IslandPosition.Default);
        island.PositionChanged += position => ChangeSettings(_settings with { Position = position });

        _notifications = new NotificationService(id => _settings.RuleFor(id), id => _settings.ShouldShow(id));
        _notifications.Arrived += island.ShowNotice;
        island.OpenAppRequested += OpenApp;

        var media = _media = new MediaService(Dispatcher);
        media.Changed += (snapshot, art) =>
        {
            _currentMedia = (snapshot, art);
            ShowContent();
        };
        island.TogglePlaybackRequested += () => _ = media.TogglePlaybackAsync();
        island.ResumeRequested += () => _ = media.ResumeAsync();
        island.NextRequested += () => _ = media.NextAsync();
        island.PreviousRequested += () => _ = media.PreviousAsync();

        var sites = _sites = new SiteService();
        sites.Changed += statuses =>
        {
            _currentSites = statuses;
            ShowContent();
        };
        island.OpenSiteRequested += id => _ = sites.OpenAsync(id);

        var attention = _attention = new AttentionService(
            id => _settings.RuleFor(id),
            id => _settings.ShowAttention && _settings.ShouldShow(id),
            name => ListApps().Find(item => item.App.Name == name).Id,
            new BadgeStore(BadgeStore.DefaultPath));
        attention.Noticed += island.ShowNotice;
        attention.BadgesRead += sites.UpdateDesktop;
        _notifications.Received += attention.Toasted;

        var jobs = new JobService(Dispatcher);
        jobs.Changed += current =>
        {
            _currentJobs = current;
            ShowContent();
        };
        jobs.Noticed += (kind, notice) => ShowNoticeIf(_settings.Shows(kind), notice);
        sites.DownloadsChanged += jobs.UpdateDownloads;

        var sensors = new SensorService();
        sensors.Changed += current =>
        {
            _currentSensors = current;
            ShowContent();
        };
        sensors.Noticed += notice => ShowNoticeIf(_settings.ShowSensors, notice);

        _tray = new TrayIcon(new TrayCommands
        {
            OpenSettings = OpenSettings,
            ToggleExpanded = island.ToggleExpanded,
            SetHidden = island.SetHiddenByUser,
            SetSilentMode = isSilent => ChangeSettings(_settings with { SilentMode = isSilent }),
            ResetPosition = ResetPosition,
            ShowSample = () => island.ShowNotice(
                new IslandNotice("Aviso de teste", "É assim que uma notificação vai aparecer.", Glyphs.Bell)),
            Exit = Shutdown,
        });
        _tray.ShowSilentMode(_settings.SilentMode);

        _ = RunNotificationsAsync(island, _notifications);
        _ = RunMediaAsync(island, media);
        _ = RunSitesAsync(island, sites);
        _ = RunJobsAsync(island, jobs);
        _ = sensors.RunAsync(_stopping.Token);
        _ = RunAttentionAsync(island, attention);
        StartDevices(island);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _stopping.Cancel();
        _media?.Dispose();
        _devices?.Dispose();
        _attention?.Dispose();
        _tray?.Dispose();
        _singleInstance?.Dispose();
        _exitSignal?.Dispose();
        base.OnExit(e);
    }

    private async Task RunNotificationsAsync(IslandWindow island, NotificationService notifications)
    {
        try
        {
            if (!await notifications.RunAsync(_stopping.Token))
            {
                island.ShowNotice(new IslandNotice(
                    "Sem acesso às notificações",
                    "Permita em Configurações > Privacidade e segurança > Notificações e abra a ilha de novo.",
                    Glyphs.Warning));
            }
        }
        catch (Exception ex)
        {
            ReportFailure(island, "As notificações não estão disponíveis", ex);
        }
    }

    private static async Task RunMediaAsync(IslandWindow island, MediaService media)
    {
        try
        {
            await media.StartAsync();
        }
        catch (Exception ex)
        {
            ReportFailure(island, "O controle de mídia não está disponível", ex);
        }
    }

    private async Task RunSitesAsync(IslandWindow island, SiteService sites)
    {
        try
        {
            await sites.RunAsync(_stopping.Token);
        }
        catch (Exception ex)
        {
            ReportFailure(island, "Os sites não estão disponíveis", ex);
        }
    }

    private async Task RunJobsAsync(IslandWindow island, JobService jobs)
    {
        try
        {
            await jobs.RunAsync(_stopping.Token);
        }
        catch (Exception ex)
        {
            ReportFailure(island, "Os trabalhos não estão disponíveis", ex);
        }
    }

    private async Task RunAttentionAsync(IslandWindow island, AttentionService attention)
    {
        try
        {
            await attention.RunAsync(_stopping.Token);
        }
        catch (OperationCanceledException)
        {
            // A ilha está fechando.
        }
        catch (Exception ex)
        {
            ReportFailure(island, "Os avisos da barra de tarefas não estão disponíveis", ex);
        }
    }

    private void StartDevices(IslandWindow island)
    {
        try
        {
            _devices = new DeviceService(Dispatcher);
            _devices.Noticed += notice => ShowNoticeIf(_settings.ShowDevices, notice);
            _devices.Start();
        }
        catch (Exception ex)
        {
            ReportFailure(island, "Os avisos de aparelhos não estão disponíveis", ex);
        }
    }

    private void ShowNoticeIf(bool isWanted, IslandNotice notice)
    {
        if (isWanted && !_settings.SilentMode)
        {
            _island!.ShowNotice(notice);
        }
    }

    private static void ReportFailure(IslandWindow island, string title, Exception exception) =>
        island.ShowNotice(new IslandNotice(title, $"Detalhes: {ErrorLog.Write(exception)}", Glyphs.Warning));

    private void LoadSettings(IslandWindow island)
    {
        try
        {
            _settings = _settingsStore.Load();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            ReportFailure(island, "Configurações ilegíveis; usando o padrão", ex);
        }
    }

    /// <summary>O único caminho para mudar as configurações: grava e aplica na hora.</summary>
    private void ChangeSettings(IslandSettings settings)
    {
        var previous = _settings;
        _settings = settings;
        try
        {
            _settingsStore.Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportFailure(_island!, "Não foi possível salvar as configurações", ex);
        }

        if (settings.SilentMode && !previous.SilentMode)
        {
            _island!.ClearNotices();
        }

        foreach (var id in settings.Apps.Keys.Where(id =>
            settings.RuleFor(id) == AppRule.Muted && previous.RuleFor(id) != AppRule.Muted))
        {
            _island!.ClearNoticesFrom(id);
        }

        ShowContent();
        _tray?.ShowSilentMode(settings.SilentMode);
        _settingsWindow?.Refresh();
    }

    /// <summary>Mostra só o que as configurações permitem.</summary>
    private void ShowContent()
    {
        _island!.ShowMedia(_settings.ShowMedia ? _currentMedia.Snapshot : null, _currentMedia.Art);
        _island.ShowSites(_settings.ShowSites ? _currentSites : []);
        _island.ShowSensors(_settings.ShowSensors ? _currentSensors : []);
        _island.ShowJobs(_currentJobs.RemoveAll(job => !_settings.Shows(job.Kind)));
    }

    private void ResetPosition()
    {
        _island!.MoveTo(IslandPosition.Default);
        ChangeSettings(_settings with { Position = null });
    }

    private void OpenSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(new SettingsView(() => _settings, ChangeSettings, ListApps), ResetPosition);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }

        _settingsWindow.Activate();
    }

    private List<(string Id, AppPreference App)> ListApps()
    {
        var apps = _settings.Apps.ToDictionary();
        foreach (var (id, name) in _attention!.SeenApps.Concat(_notifications!.SeenApps))
        {
            apps[id] = new AppPreference(name, _settings.RuleFor(id));
        }

        return [.. apps
            .Select(app => (app.Key, app.Value))
            .OrderBy(app => app.Value.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private void OpenApp(IslandNotice notice)
    {
        if (notice.DownloadId.Split(':') is [var connection, var download])
        {
            _ = _sites!.ShowDownloadAsync(int.Parse(connection), int.Parse(download));
            return;
        }

        if (!(notice.Window != 0 ? NativeMethods.Activate(notice.Window) : AppLauncher.TryOpen(notice.AppId)))
        {
            _island!.ShowNotice(new IslandNotice(
                $"Não foi possível abrir {notice.AppName}", "Abra pelo menu Iniciar.", Glyphs.Warning));
        }
    }

    private void CloseWithError(Exception exception)
    {
        // O diálogo deixa a interface rodando; sem parar tudo, o mesmo erro abriria outro a cada instante.
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        _stopping.Cancel();
        _media?.Dispose();
        _island?.Close();

        var logPath = ErrorLog.Write(exception);
        MessageBox.Show(
            $"A Topilha encontrou um erro e precisa fechar.\n\n{exception.Message}\n\nDetalhes: {logPath}",
            "Topilha",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        Shutdown(1);
    }
}
