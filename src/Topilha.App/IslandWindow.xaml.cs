using System.Collections.Immutable;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Topilha.Core;
using MousePointer = System.Windows.Forms.Cursor;
using Screen = System.Windows.Forms.Screen;

namespace Topilha.App;

public partial class IslandWindow : Window
{
    private const double ClickTolerance = 8;
    private const double DragTolerance = 6;
    private const double CompactHeight = 30;
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan FadeInDuration = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan FadeOutDuration = TimeSpan.FromMilliseconds(100);

    // Depois de um engasgo, a ilha continua de onde estava em vez de dar um salto.
    private static readonly TimeSpan MaxFrame = TimeSpan.FromMilliseconds(34);
    private static readonly TimeSpan FirstFrame = TimeSpan.FromMilliseconds(16);
    private static readonly TimeSpan PressDuration = TimeSpan.FromMilliseconds(120);
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    private readonly DispatcherTimer _timer;
    private readonly ForegroundWatcher _foreground = new();
    private IslandState _state = IslandState.Initial;
    private (IslandMode Mode, IslandContent Content, IslandLayout Layout, bool HasUnread, bool HasJobs, bool HasSensors) _shown = ViewOf(IslandState.Initial);
    private readonly Dictionary<IslandNotice, ImageSource?> _noticeIcons = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<UIElement, bool> _fadeTargets = [];
    private ImageSource? _shownArt;
    private IslandNotice? _shownNotice;
    private (string Title, string Artist) _shownTrack;
    private ImmutableList<SiteStatus>? _shownSites;
    private ImmutableList<JobRow> _shownJobs = [];
    private IslandPosition _position = IslandPosition.Default;
    private IslandPlacement _placement;
    private System.Drawing.Point _pressedAt;
    private (double X, double Y) _grab;
    private Spring _width = new(ViewOf(IslandState.Initial).Layout.Width);
    private Spring _height = new(ViewOf(IslandState.Initial).Layout.Height);
    private Spring _radius = new(ViewOf(IslandState.Initial).Layout.Radius);
    private TimeSpan? _lastFrame;
    private bool _isGrowing;
    private bool _isMorphing;
    private bool _isDragging;
    private bool _isPressed;

    public IslandWindow()
    {
        InitializeComponent();
        _timer = new DispatcherTimer(TickInterval, DispatcherPriority.Background, OnTick, Dispatcher);
        UpdateClock();
        Render();
    }

    public event Action<IslandNotice>? OpenAppRequested;
    public event Action<string>? OpenSiteRequested;
    public event Action? TogglePlaybackRequested;

    /// <summary>A pessoa arrastou a ilha para outro lugar.</summary>
    public event Action<IslandPosition>? PositionChanged;
    public event Action? ResumeRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;

    public void MoveTo(IslandPosition position)
    {
        _position = position;
        Place();
    }

    public void ToggleExpanded() => Apply(_state.Toggled());

    public void SetHiddenByUser(bool isHidden) => Apply(_state.HiddenByUserChanged(isHidden));

    public void ShowNotice(IslandNotice notice) => ShowNotice(notice, icon: null);

    public void ShowNotice(IslandNotice notice, ImageSource? icon)
    {
        _noticeIcons[notice] = icon;
        Apply(_state.NoticeArrived(notice, DateTimeOffset.UtcNow));
    }

    public void ClearNotices() => Apply(_state.NoticesCleared());

    public void ClearNoticesFrom(string appId) => Apply(_state.NoticesClearedFrom(appId));

    public void ShowSites(ImmutableList<SiteStatus> sites) => Apply(_state.SitesChanged(sites));

    public void ShowJobs(ImmutableList<Job> jobs) => Apply(_state.JobsChanged(jobs));

    public void ShowSensors(ImmutableList<SensorUse> sensors) => Apply(_state.SensorsChanged(sensors));

    public void ShowMedia(MediaSnapshot? media, ImageSource? art)
    {
        // Sem mídia, a capa anterior fica no lugar enquanto a visualização desaparece.
        if (media is not null && (_state.Media is null || !ReferenceEquals(art, _shownArt)))
        {
            _shownArt = art;
            var brush = art is null ? null : new ImageBrush(art) { Stretch = Stretch.UniformToFill };
            CompactArt.Background = brush;
            ExpandedArt.Background = brush;

            // Capas com partes transparentes deixariam o símbolo aparecer por trás.
            CompactArtGlyph.Visibility = ExpandedArtGlyph.Visibility = art is null ? Visibility.Visible : Visibility.Hidden;
            FadeFromZero(ExpandedArt);
            FadeFromZero(CompactArt);
        }

        Apply(_state.MediaChanged(media));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeMethods.MakeNonActivating(new WindowInteropHelper(this).Handle);
        Place();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    protected override void OnClosed(EventArgs e)
    {
        // Evento estático: sem isto, a janela nunca seria liberada.
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _timer.Stop();
        StopMorph();
        base.OnClosed(e);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => Place());

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);

        // Só depois que o WPF aplicar o novo tamanho físico da janela.
        Dispatcher.BeginInvoke(() => Place(keepSide: _isDragging));
    }

    /// <param name="keepSide">Trocar o lado para onde a ilha abre no meio do arraste a faria pular.</param>
    private void Place(bool keepSide = false)
    {
        // O monitor escolhido pode ter sido desligado.
        var screen = Array.Find(Screen.AllScreens, item => item.DeviceName == _position.Monitor)
            ?? Screen.PrimaryScreen
            ?? Screen.AllScreens[0];
        var (area, scale) = Measure(screen);
        _placement = IslandPlacement.For(_position, area, scale, keepSide ? _placement.OpensUpward : null);

        Pill.VerticalAlignment = _placement.OpensUpward ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        Pill.Margin = _placement.OpensUpward
            ? new Thickness(0, 0, 0, IslandPlacement.Margin)
            : new Thickness(0, IslandPlacement.Margin, 0, 0);
        Pill.RenderTransformOrigin = new Point(0.5, _placement.OpensUpward ? 1 : 0);
        PillShift.X = _placement.OffsetFor(_width.Value);
        NativeMethods.MoveTo(new WindowInteropHelper(this).Handle, _placement.Left, _placement.Top);
    }

    private static (ScreenRect Area, double Scale) Measure(Screen screen)
    {
        var area = screen.WorkingArea;
        return (
            new ScreenRect(area.Left, area.Top, area.Right, area.Bottom),
            NativeMethods.ScaleAt(area.Left + (area.Width / 2), area.Top + (area.Height / 2)));
    }

    private void OnTick(object? sender, EventArgs e)
    {
        UpdateClock();
        UpdateMediaProgress();
        RenderJobRows();
        Apply(_state
            .FullscreenChanged(_foreground.IsFullscreenOnMonitorOf(new WindowInteropHelper(this).Handle))
            .Tick(DateTimeOffset.UtcNow));
    }

    private void OnOpenAppClicked(object sender, RoutedEventArgs e)
    {
        if (_state.Notice is { } notice)
        {
            ToggleExpanded();
            OpenAppRequested?.Invoke(notice);
        }
    }

    // Botões desativados ignoram o clique, que chegaria à pílula e recolheria a ilha.
    private void OnMediaControlsPressed(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void OnSiteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: SiteChip chip })
        {
            ToggleExpanded();
            OpenSiteRequested?.Invoke(chip.Id);
        }
    }

    private void OnPlaybackClicked(object sender, RoutedEventArgs e) => TogglePlaybackRequested?.Invoke();

    private void OnResumeClicked(object sender, RoutedEventArgs e) => ResumeRequested?.Invoke();

    private void OnNextClicked(object sender, RoutedEventArgs e) => NextRequested?.Invoke();

    private void OnPreviousClicked(object sender, RoutedEventArgs e) => PreviousRequested?.Invoke();

    // ClipToBounds recorta em retângulo e deixaria o conteúdo vazar pelos cantos durante a animação.
    private void OnPillContentSizeChanged(object sender, SizeChangedEventArgs e) =>
        PillContent.Clip = new RectangleGeometry(new Rect(e.NewSize), PillShape.RadiusX, PillShape.RadiusY);

    private void OnPointerEntered(object sender, MouseEventArgs e) => Apply(_state.PointerEntered());

    private void OnPointerLeft(object sender, MouseEventArgs e)
    {
        Apply(_state.PointerLeft(DateTimeOffset.UtcNow));
    }

    private void OnPressed(object sender, MouseButtonEventArgs e)
    {
        // Sem a captura, a pílula encolhe sob o ponteiro e o clique perto da borda se perde.
        _isPressed = Pill.CaptureMouse();
        _pressedAt = MousePointer.Position;
        AnimateScale(0.97);
    }

    private void OnPointerMoved(object sender, MouseEventArgs e)
    {
        if (!_isPressed)
        {
            return;
        }

        var cursor = MousePointer.Position;
        var screen = Screen.FromPoint(cursor);
        var (area, scale) = Measure(screen);
        if (!_isDragging)
        {
            // Um clique quase sempre treme alguns pixels.
            if (Math.Max(Math.Abs(cursor.X - _pressedAt.X), Math.Abs(cursor.Y - _pressedAt.Y)) < DragTolerance * scale)
            {
                return;
            }

            _isDragging = true;
            _grab = GrabPill(area, scale);
        }

        _position = IslandPlacement.PositionAt(
            screen.DeviceName, cursor.X + _grab.X, cursor.Y + _grab.Y, area, scale);
        Place(keepSide: true);
    }

    /// <returns>Do ponteiro até a pílula, em pixels, para ela não pular ao começar a andar.</returns>
    private (double X, double Y) GrabPill(ScreenRect area, double scale)
    {
        if (_state.IsExpanded)
        {
            // Aberta, a ilha recolhe para o ponteiro, que pode estar longe de onde a pílula ficava.
            ToggleExpanded();
            return (0, -CompactHeight / 2 * scale);
        }

        var (centerX, top) = IslandPlacement.PillAt(_position, area, scale);
        return (centerX - _pressedAt.X, top - _pressedAt.Y);
    }

    private void OnReleased(object sender, MouseButtonEventArgs e)
    {
        var bounds = new Rect(Pill.RenderSize);
        bounds.Inflate(ClickTolerance, ClickTolerance);
        var isClick = _isPressed && !_isDragging && bounds.Contains(e.GetPosition(Pill));

        Pill.ReleaseMouseCapture();
        if (isClick)
        {
            ToggleExpanded();
        }
    }

    private void OnPointerCaptureLost(object sender, MouseEventArgs e)
    {
        _isPressed = false;
        AnimateScale(1);
        if (_isDragging)
        {
            _isDragging = false;
            Place();
            PositionChanged?.Invoke(_position);
        }
    }

    private void Apply(IslandState next)
    {
        if (ReferenceEquals(next, _state))
        {
            return;
        }

        _state = next;
        ForgetFinishedNotices();
        Render();

        if (ViewOf(next) != _shown)
        {
            TransitionTo(next);
        }
    }

    // Com mídia tocando, o tamanho não muda quando chegam não lidas ou trabalhos, mas eles precisam aparecer.
    private static (IslandMode Mode, IslandContent Content, IslandLayout Layout, bool HasUnread, bool HasJobs, bool HasSensors) ViewOf(
        IslandState state) =>
        (state.Mode, state.Content, state.Layout, state.TotalUnread > 0, !state.Jobs.IsEmpty, !state.Sensors.IsEmpty);

    private void ForgetFinishedNotices()
    {
        foreach (var notice in _noticeIcons.Keys)
        {
            if (!ReferenceEquals(notice, _state.Notice)
                && !_state.PendingNotices.Any(pending => ReferenceEquals(pending, notice)))
            {
                _noticeIcons.Remove(notice);
            }
        }
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        var time = now.ToString("HH:mm", Portuguese);
        CompactClock.Text = time;
        ExpandedClock.Text = time;
        ExpandedDate.Text = now.ToString("dddd, d 'de' MMMM", Portuguese);
    }

    // Sem aviso ou mídia, o conteúdo anterior fica no lugar enquanto a visualização desaparece.
    private void Render()
    {
        if (_state.Notice is { } notice)
        {
            if (!ReferenceEquals(notice, _shownNotice))
            {
                _shownNotice = notice;
                FadeFromZero(NoticeContent);
            }

            var icon = _noticeIcons.GetValueOrDefault(notice);
            NoticeIcon.Source = icon;
            NoticeGlyph.Text = icon is null ? notice.Glyph : "";
            NoticeTitle.Text = OnOneLine(notice.Title);
            NoticeBody.Text = OnOneLine(notice.Body);
            NoticeBody.Visibility = notice.Body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ExpandedNoticeTitle.Text = OnOneLine(notice.Title);
            ExpandedNoticeBody.Text = notice.Body;
            ExpandedNoticeApp.Text = notice.AppName;
            OpenAppLabel.Text = notice.DownloadId.Length > 0 ? "Mostrar na pasta" : "Abrir";
            OpenAppButton.Visibility = notice.AppId.Length > 0 || notice.DownloadId.Length > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        if (_state.Media is { } media)
        {
            if (_shownTrack != (media.Title, media.Artist))
            {
                _shownTrack = (media.Title, media.Artist);
                FadeFromZero(MediaText);
            }

            MediaTitle.Text = media.Title;
            MediaArtist.Text = media.Artist;
            PlaybackGlyph.Text = media.IsPlaying ? Glyphs.Pause : Glyphs.Play;
            AutomationProperties.SetName(PlaybackButton, media.IsPlaying ? "Pausar" : "Reproduzir");
            CompactResume.Visibility = media.IsPlaying ? Visibility.Collapsed : Visibility.Visible;
            CompactPlaying.Visibility = media.IsPlaying ? Visibility.Visible : Visibility.Hidden;
            PlaybackButton.IsEnabled = media.CanTogglePlayback;
            PreviousButton.IsEnabled = media.CanGoPrevious;
            NextButton.IsEnabled = media.CanGoNext;
            MediaProgressTrack.Visibility = media.Duration > TimeSpan.Zero ? Visibility.Visible : Visibility.Hidden;
            UpdateMediaProgress();
        }

        // Só quando muda: recriar os botões cancelaria um clique em andamento.
        if (!ReferenceEquals(_state.Sites, _shownSites))
        {
            _shownSites = _state.Sites;
            RenderSites(_state.Sites);
        }

        NothingHappening.Visibility = _state is { Sites.IsEmpty: true, Jobs.IsEmpty: true, Sensors.IsEmpty: true } ? Visibility.Visible : Visibility.Collapsed;
        RenderCompactJob();
        RenderCompactSensor();
        RenderJobRows();
    }

    // Na ilha fechada cabe um trabalho só: o que precisa de atenção ou o mais recente.
    private void RenderCompactJob()
    {
        if ((_state.Jobs.Find(job => job.State == JobState.NeedsAttention) ?? _state.Jobs.FirstOrDefault()) is not { } job)
        {
            return;
        }

        CompactJobGlyph.Text = Glyphs.For(job.Kind);
        CompactJobRing.Stroke = JobRow.ColorFor(job.State);

        // Sem progresso não há arco, então o anel inteiro mostra que algo precisa de atenção.
        CompactJobTrack.Stroke = job.State == JobState.NeedsAttention ? JobRow.ColorFor(job.State) : JobRow.Track;
        CompactJobRing.Data = ProgressRing.Create(job.Progress ?? 0, CompactJobTrack.Width, CompactJobTrack.StrokeThickness);
    }

    // A câmera vem primeiro na lista e tem preferência; a ilha aberta mostra as duas coisas.
    private void RenderCompactSensor()
    {
        if (_state.Sensors is [var first, ..])
        {
            CompactSensor.Text = Glyphs.For(first.Kind);
            CompactSensor.Foreground = JobRow.ColorFor(first.Kind);
        }
    }

    // Também a cada instante, porque o tempo dos comandos corre sem nenhum evento.
    private void RenderJobRows()
    {
        if (_state.Mode != IslandMode.Expanded || (_state.Jobs.IsEmpty && _state.Sensors.IsEmpty))
        {
            return;
        }

        var rows = JobRow.From(_state.Sensors, _state.Jobs, DateTimeOffset.UtcNow);
        if (!rows.SequenceEqual(_shownJobs))
        {
            _shownJobs = rows;
            JobsView.ItemsSource = rows;
        }
    }

    private void RenderSites(ImmutableList<SiteStatus> sites)
    {
        if (!sites.IsEmpty)
        {
            SitesView.ItemsSource = sites.Select(SiteChip.From).ToList();
        }

        var unread = sites.Where(item => item.Unread > 0).ToList();
        if (unread.Count > 0)
        {
            // Com um site só, a cor diz qual é; com mais de um, o número é a soma.
            CompactUnread.Background = unread is [var only] ? SiteChip.From(only).Color : Brushes.White;
            CompactUnreadCount.Text = SiteChip.Format(_state.TotalUnread);
        }
    }

    private void UpdateMediaProgress()
    {
        if (_state is { Content: IslandContent.Media, Mode: IslandMode.Expanded, Media: { } media })
        {
            MediaProgress.Width = MediaProgressTrack.ActualWidth * media.ProgressAt(DateTimeOffset.UtcNow);
        }
    }

    private static string OnOneLine(string text) => text.ReplaceLineEndings(" ");

    private void TransitionTo(IslandState state)
    {
        var wasHidden = _shown.Mode == IslandMode.Hidden;
        _shown = ViewOf(state);
        var (mode, content, layout, hasUnread, hasJobs, hasSensors) = _shown;

        if (wasHidden)
        {
            Show();
        }

        StartMorph();

        var isCompact = mode is IslandMode.Compact or IslandMode.Hover;
        var isExpanded = mode is IslandMode.Expanded;
        Fade(CompactClock, isCompact);
        Fade(CompactMediaView, isCompact && content is IslandContent.Media);
        Fade(CompactArtSlot, !hasJobs);
        Fade(CompactJob, isCompact && hasJobs);
        Fade(CompactSensor, isCompact && hasSensors);
        Fade(CompactPlaying, !hasUnread);
        Fade(CompactUnread, isCompact && hasUnread);
        var showsSites = isExpanded && content is not IslandContent.Notice && !state.Sites.IsEmpty;
        if (showsSites)
        {
            // Ao recolher, os botões desaparecem onde estão.
            SitesView.HorizontalAlignment = content is IslandContent.Media ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        }

        Fade(SitesView, showsSites);
        var showsJobs = isExpanded && content is not IslandContent.Notice && (hasJobs || hasSensors);
        if (showsJobs)
        {
            // Alinha a lista com o relógio ou com a capa da mídia.
            var side = content is IslandContent.Media ? 24 : 28;
            JobsView.Width = layout.Width - (2 * side);
            JobsView.Margin = new Thickness(0, IslandLayout.JobsTop(content), 0, 0);
        }

        Fade(JobsView, showsJobs);
        JobsView.IsHitTestVisible = false;
        Fade(NoticeView, mode is IslandMode.Notice);
        Fade(ExpandedClockView, isExpanded && content is IslandContent.Clock);
        Fade(ExpandedNoticeView, isExpanded && content is IslandContent.Notice);
        Fade(ExpandedMediaView, isExpanded && content is IslandContent.Media);
        Fade(Pill, mode is not IslandMode.Hidden, onCompleted: HideIfStillHidden);
    }

    // A ilha pode ter voltado a aparecer enquanto o fade terminava.
    private void HideIfStillHidden()
    {
        if (_shown.Mode == IslandMode.Hidden)
        {
            Hide();
        }
    }

    private void StartMorph()
    {
        var layout = _shown.Layout;
        _isGrowing = layout.Height > _height.Value || layout.Width > _width.Value;
        if (!SystemParameters.ClientAreaAnimation)
        {
            FinishMorph();
        }
        else if (!_isMorphing)
        {
            _isMorphing = true;
            _lastFrame = null;

            // Arredondar para pixels inteiros faria a pílula e o texto tremerem no caminho.
            Pill.UseLayoutRounding = false;
            CompositionTarget.Rendering += OnFrame;
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        var elapsed = now - _lastFrame ?? FirstFrame;
        if (elapsed <= TimeSpan.Zero)
        {
            // O WPF pode avisar mais de uma vez sobre o mesmo quadro.
            return;
        }

        _lastFrame = now;
        elapsed = elapsed < MaxFrame ? elapsed : MaxFrame;

        // Abre com um leve balanço; recolhe direto ao lugar.
        var (stiffness, damping) = _isGrowing ? (17, 0.78) : (20, 1.0);
        var layout = _shown.Layout;
        _width = _width.Step(layout.Width, elapsed, stiffness, damping);
        _height = _height.Step(layout.Height, elapsed, stiffness, damping);
        _radius = _radius.Step(layout.Radius, elapsed, stiffness, damping);
        if (_width.IsSettledAt(layout.Width) && _height.IsSettledAt(layout.Height) && _radius.IsSettledAt(layout.Radius))
        {
            FinishMorph();
        }
        else
        {
            ShapePill();
        }
    }

    private void FinishMorph()
    {
        var layout = _shown.Layout;
        (_width, _height, _radius) = (new(layout.Width), new(layout.Height), new(layout.Radius));
        StopMorph();
        ShapePill();
    }

    private void StopMorph()
    {
        CompositionTarget.Rendering -= OnFrame;
        _isMorphing = false;
        Pill.UseLayoutRounding = true;
    }

    private void ShapePill()
    {
        Pill.Width = _width.Value;
        Pill.Height = _height.Value;
        PillShape.RadiusX = PillShape.RadiusY = Math.Min(_radius.Value, _height.Value / 2);
        PillShift.X = _placement.OffsetFor(_width.Value);
    }

    private void AnimateScale(double scale)
    {
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        PillScale.BeginAnimation(ScaleTransform.ScaleXProperty, CreateAnimation(scale, PressDuration, easing));
        PillScale.BeginAnimation(ScaleTransform.ScaleYProperty, CreateAnimation(scale, PressDuration, easing));
    }

    private void Fade(UIElement element, bool isVisible, Action? onCompleted = null)
    {
        // Recomeçar a cada mudança da ilha poderia deixar botões invisíveis, mas clicáveis, por tempo demais.
        if (_fadeTargets.TryGetValue(element, out var target) && target == isVisible)
        {
            return;
        }

        _fadeTargets[element] = isVisible;

        // Opacidade zero ainda recebe cliques, e os botões ficam empilhados no mesmo lugar.
        element.IsHitTestVisible = isVisible;

        // O que entra espera o que sai, para os textos não se misturarem.
        var duration = isVisible ? FadeOutDuration + FadeInDuration : FadeOutDuration;
        var animation = new DoubleAnimationUsingKeyFrames { Duration = AnimationDuration(duration) };
        if (isVisible && SystemParameters.ClientAreaAnimation)
        {
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(element.Opacity, FadeOutDuration));
        }

        animation.KeyFrames.Add(new LinearDoubleKeyFrame(isVisible ? 1 : 0, KeyTime.FromPercent(1)));
        if (onCompleted is not null)
        {
            animation.Completed += (_, _) => onCompleted();
        }

        element.BeginAnimation(OpacityProperty, animation);
    }

    /// <summary>Suaviza a troca do conteúdo de algo que continua no mesmo lugar.</summary>
    private static void FadeFromZero(UIElement element) => element.BeginAnimation(
        OpacityProperty, new DoubleAnimation(0, 1, AnimationDuration(FadeInDuration)));

    // Respeita "Efeitos de animação" desligado nas configurações de acessibilidade do Windows.
    private static Duration AnimationDuration(TimeSpan duration) =>
        SystemParameters.ClientAreaAnimation ? duration : TimeSpan.Zero;

    // Sem "From", cada animação parte do valor atual e pode ser interrompida no meio.
    private static DoubleAnimation CreateAnimation(double to, TimeSpan duration, IEasingFunction easing) => new()
    {
        To = to,
        Duration = AnimationDuration(duration),
        EasingFunction = easing,
    };
}
