using System.Windows.Media;
using System.Windows.Threading;
using Topilha.Core;
using Windows.Media.Control;

namespace Topilha.App;

/// <summary>
/// Acompanha a mídia que o Windows considera atual (Spotify, navegador etc.) e a controla.
/// Os eventos do Windows chegam em outras threads e são levados para a da interface.
/// </summary>
internal sealed class MediaService(Dispatcher dispatcher) : IDisposable
{
    private const int ArtPixels = 144;

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private (string Title, string Artist)? _track;
    private ImageSource? _art;
    private MediaSnapshot? _lastSnapshot;
    private int _trackVersion;
    private bool _isDisposed;

    public event Action<MediaSnapshot?, ImageSource?>? Changed;

    public async Task StartAsync()
    {
        _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        if (_isDisposed)
        {
            return;
        }

        _manager.CurrentSessionChanged += OnCurrentSessionChanged;
        await AttachAsync();
    }

    public Task TogglePlaybackAsync() => SendAsync(session => session.TryTogglePlayPauseAsync().AsTask());

    /// <summary>Só toca: clicar duas vezes seguidas não pode pausar de novo.</summary>
    public Task ResumeAsync() => SendAsync(session => session.TryPlayAsync().AsTask());

    public Task NextAsync() => SendAsync(session => session.TrySkipNextAsync().AsTask());

    public Task PreviousAsync() => SendAsync(session => session.TrySkipPreviousAsync().AsTask());

    public void Dispose()
    {
        _isDisposed = true;
        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
        }

        Detach();
    }

    private void OnCurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args) =>
        dispatcher.BeginInvoke(() => _ = AttachAsync());

    private void OnTrackChanged(
        GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) =>
        dispatcher.BeginInvoke(() => _ = ReadTrackAsync());

    private void OnPlaybackChanged(
        GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) =>
        dispatcher.BeginInvoke(Publish);

    private void OnTimelineChanged(
        GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args) =>
        dispatcher.BeginInvoke(Publish);

    private async Task AttachAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        Detach();
        try
        {
            _session = _manager?.GetCurrentSession();
            if (_session is not null)
            {
                _session.MediaPropertiesChanged += OnTrackChanged;
                _session.PlaybackInfoChanged += OnPlaybackChanged;
                _session.TimelinePropertiesChanged += OnTimelineChanged;
            }
        }
        catch (Exception ex)
        {
            ErrorLog.WriteOnce(ex);
            _session = null;
        }

        await ReadTrackAsync();
    }

    private void Detach()
    {
        var session = _session;
        _session = null;
        _track = null;
        _art = null;
        _lastSnapshot = null;
        if (session is null)
        {
            return;
        }

        try
        {
            session.MediaPropertiesChanged -= OnTrackChanged;
            session.PlaybackInfoChanged -= OnPlaybackChanged;
            session.TimelinePropertiesChanged -= OnTimelineChanged;
        }
        catch (Exception ex)
        {
            // O app de mídia pode já ter fechado.
            ErrorLog.WriteOnce(ex);
        }
    }

    private async Task ReadTrackAsync()
    {
        // Ao pular várias faixas, só a leitura mais recente vale.
        var version = ++_trackVersion;
        if (_session is { } session)
        {
            try
            {
                var properties = await session.TryGetMediaPropertiesAsync();
                var art = await WinRtImage.LoadAsync(properties?.Thumbnail, ArtPixels);
                if (version != _trackVersion)
                {
                    return;
                }

                _track = properties is null ? null : (properties.Title, properties.Artist);
                _art = art;
            }
            catch (Exception ex)
            {
                ErrorLog.WriteOnce(ex);
                if (version != _trackVersion)
                {
                    return;
                }

                _track = null;
            }
        }

        Publish();
    }

    private void Publish()
    {
        if (!_isDisposed)
        {
            _lastSnapshot = CreateSnapshot();
            Changed?.Invoke(_lastSnapshot, _art);
        }
    }

    private MediaSnapshot? CreateSnapshot()
    {
        if (_session is not { } session || _track is not { } track)
        {
            return null;
        }

        try
        {
            // Apesar da assinatura, o Windows às vezes devolve nulo por um instante, sem a mídia ter acabado.
            var playback = session.GetPlaybackInfo();
            if (playback is null)
            {
                return _lastSnapshot;
            }

            if (playback.PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed
                or GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped)
            {
                return null;
            }

            var timeline = session.GetTimelineProperties();
            if (timeline is null || playback.Controls is null)
            {
                return _lastSnapshot;
            }

            var controls = playback.Controls;
            return new MediaSnapshot(
                Title: string.IsNullOrWhiteSpace(track.Title) ? "Mídia em reprodução" : track.Title,
                Artist: track.Artist ?? "",
                IsPlaying: playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                CanTogglePlayback: controls.IsPlayPauseToggleEnabled || controls.IsPlayEnabled || controls.IsPauseEnabled,
                CanGoPrevious: controls.IsPreviousEnabled,
                CanGoNext: controls.IsNextEnabled,
                Position: timeline.Position - timeline.StartTime,
                Duration: timeline.EndTime - timeline.StartTime,
                // Apps que nunca informaram a posição deixam a data em 1601.
                UpdatedAt: timeline.LastUpdatedTime.Year < 2000 ? DateTimeOffset.UtcNow : timeline.LastUpdatedTime,
                PlaybackRate: playback.PlaybackRate ?? 1);
        }
        catch (Exception ex)
        {
            ErrorLog.WriteOnce(ex);
            return null;
        }
    }

    private async Task SendAsync(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> command)
    {
        if (_session is not { } session)
        {
            return;
        }

        try
        {
            await command(session);
        }
        catch (Exception ex)
        {
            ErrorLog.WriteOnce(ex);
        }
    }
}
