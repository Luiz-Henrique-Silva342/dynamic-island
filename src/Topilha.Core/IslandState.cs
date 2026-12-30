using System.Collections.Immutable;

namespace Topilha.Core;

public enum IslandMode
{
    Hidden,
    Compact,
    Hover,
    Notice,
    Expanded,
}

/// <summary>O que a ilha mostra dentro do modo atual.</summary>
public enum IslandContent
{
    Clock,
    Media,
    Notice,
}

/// <param name="Glyph">Caractere da fonte Segoe Fluent Icons, usado quando o app não tem ícone.</param>
/// <param name="AppId">Identificador do app no Windows (AUMID); vazio se não houver app para abrir.</param>
/// <param name="DownloadId">Download que o botão do aviso mostra na pasta; vazio nos outros avisos.</param>
/// <param name="Window">Janela que o botão do aviso traz para a frente; zero para abrir pelo app.</param>
/// <param name="IsKept">Só existe na ilha: se ela estiver oculta, o aviso espera em vez de se perder.</param>
public sealed record IslandNotice(
    string Title,
    string Body,
    string Glyph,
    string AppName = "",
    string AppId = "",
    bool IsPriority = false,
    string DownloadId = "",
    bool IsKept = false,
    nint Window = 0);

/// <summary>
/// Estado imutável da ilha. Cada evento devolve um novo estado, e o relógio
/// sempre vem de fora para que as regras de tempo possam ser testadas.
/// </summary>
public sealed record IslandState
{
    public const int MaxPendingNotices = 10;
    public static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(5);

    /// <summary>Tempo de cada aviso quando há outros esperando.</summary>
    public static readonly TimeSpan BusyNoticeDuration = TimeSpan.FromSeconds(2.5);
    public static readonly TimeSpan CollapseDelay = TimeSpan.FromMilliseconds(700);

    public static IslandState Initial { get; } = new();

    public bool IsPointerOver { get; private init; }
    public bool IsExpanded { get; private init; }
    public bool IsFullscreen { get; private init; }
    public bool IsHiddenByUser { get; private init; }
    public IslandNotice? Notice { get; private init; }
    public ImmutableList<IslandNotice> PendingNotices { get; private init; } = [];
    public MediaSnapshot? Media { get; private init; }
    public ImmutableList<SiteStatus> Sites { get; private init; } = [];
    public ImmutableList<Job> Jobs { get; private init; } = [];
    public ImmutableList<SensorUse> Sensors { get; private init; } = [];
    public int TotalUnread => Sites.Sum(item => item.Unread);

    private DateTimeOffset NoticeShownAt { get; init; }
    private DateTimeOffset NoticeHeldUntil { get; init; }
    private DateTimeOffset? CollapseAt { get; init; }

    public IslandMode Mode => this switch
    {
        { IsHiddenByUser: true } or { IsFullscreen: true } => IslandMode.Hidden,
        { IsExpanded: true } => IslandMode.Expanded,
        { Notice: not null } => IslandMode.Notice,
        { IsPointerOver: true } => IslandMode.Hover,
        _ => IslandMode.Compact,
    };

    public IslandContent Content => Mode switch
    {
        IslandMode.Notice => IslandContent.Notice,
        IslandMode.Expanded when Notice is not null => IslandContent.Notice,
        IslandMode.Expanded when Media is not null => IslandContent.Media,
        // Pausada, a mídia continua à vista para poder ser retomada pela ilha.
        IslandMode.Compact or IslandMode.Hover when Media is { IsPlaying: true } or { CanTogglePlayback: true } => IslandContent.Media,
        _ => IslandContent.Clock,
    };

    public IslandLayout Layout =>
        IslandLayout.For(Mode, Content, hasSites: !Sites.IsEmpty, hasUnread: TotalUnread > 0, Jobs.Count, Sensors.Count);

    public IslandState PointerEntered() => this with { IsPointerOver = true, CollapseAt = null };

    public IslandState PointerLeft(DateTimeOffset now) => this with
    {
        IsPointerOver = false,
        CollapseAt = IsExpanded ? now + CollapseDelay : null,
        NoticeHeldUntil = now + CollapseDelay,
    };

    /// <summary>Abre a ilha ou, se já estiver aberta, recolhe e dispensa o aviso.</summary>
    public IslandState Toggled() => IsExpanded
        ? this with { IsExpanded = false, CollapseAt = null, Notice = null }
        : this with { IsExpanded = true, CollapseAt = null };

    public IslandState MediaChanged(MediaSnapshot? media) => this with { Media = media };

    public IslandState SitesChanged(ImmutableList<SiteStatus> sites) => this with { Sites = sites };

    public IslandState JobsChanged(ImmutableList<Job> jobs) => this with { Jobs = jobs };

    public IslandState SensorsChanged(ImmutableList<SensorUse> sensors) => this with { Sensors = sensors };

    public IslandState NoticeArrived(IslandNotice notice, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(notice);

        // Oculta, a ilha não acumula os avisos que continuam na central do Windows.
        if (Mode == IslandMode.Hidden && !notice.IsKept)
        {
            return this;
        }

        // Aberta, o conteúdo não pode trocar sob o ponteiro de quem vai clicar em um botão.
        return Notice is null && !IsExpanded && Mode != IslandMode.Hidden
            ? Showing(notice, now)
            : this with { PendingNotices = Enqueue(PendingNotices, notice) };
    }

    /// <summary>Descarta o aviso atual e os que esperam (ao ligar o modo silencioso).</summary>
    public IslandState NoticesCleared() => this with { Notice = null, PendingNotices = [] };

    /// <summary>Descarta os avisos de um app (ao silenciá-lo).</summary>
    public IslandState NoticesClearedFrom(string appId) => this with
    {
        Notice = Notice?.AppId == appId ? null : Notice,
        PendingNotices = PendingNotices.RemoveAll(item => item.AppId == appId),
    };

    public IslandState FullscreenChanged(bool isFullscreen) =>
        isFullscreen == IsFullscreen ? this : ResetInteraction() with { IsFullscreen = isFullscreen };

    public IslandState HiddenByUserChanged(bool isHidden) =>
        isHidden == IsHiddenByUser ? this : ResetInteraction() with { IsHiddenByUser = isHidden };

    public IslandState Tick(DateTimeOffset now)
    {
        var next = this;

        if (next.CollapseAt <= now)
        {
            next = next with { IsExpanded = false, CollapseAt = null };
        }

        if (next.Notice is not null && next.IsNoticeExpired(now))
        {
            next = next with { Notice = null };
        }

        if (next is { Notice: null, IsExpanded: false, PendingNotices: [var first, ..] }
            && next.Mode != IslandMode.Hidden)
        {
            next = next.Showing(first, now) with { PendingNotices = next.PendingNotices.RemoveAt(0) };
        }

        return next;
    }

    private IslandState Showing(IslandNotice notice, DateTimeOffset now) =>
        this with { Notice = notice, NoticeShownAt = now, NoticeHeldUntil = now };

    private bool IsNoticeExpired(DateTimeOffset now)
    {
        // Enquanto o ponteiro está em cima, a pessoa ainda está lendo o aviso.
        if (IsPointerOver || now < NoticeHeldUntil)
        {
            return false;
        }

        var duration = PendingNotices.IsEmpty ? NoticeDuration : BusyNoticeDuration;
        return now >= NoticeShownAt + duration;
    }

    // Prioritários passam à frente dos comuns, mantendo a ordem de chegada entre si.
    private static ImmutableList<IslandNotice> Enqueue(ImmutableList<IslandNotice> pending, IslandNotice notice)
    {
        var firstCommon = pending.FindIndex(item => !item.IsPriority);
        var queued = notice.IsPriority && firstCommon >= 0 ? pending.Insert(firstCommon, notice) : pending.Add(notice);
        if (queued.Count <= MaxPendingNotices)
        {
            return queued;
        }

        var oldestCommon = queued.FindIndex(item => !item.IsPriority);
        return queued.RemoveAt(Math.Max(oldestCommon, 0));
    }

    // A janela oculta não recebe "ponteiro saiu", então o estado é limpo aqui.
    private IslandState ResetInteraction()
    {
        var pending = PendingNotices.RemoveAll(item => !item.IsKept);
        return this with
        {
            IsPointerOver = false,
            IsExpanded = false,
            CollapseAt = null,
            Notice = null,
            PendingNotices = Notice is { IsKept: true } interrupted ? pending.Insert(0, interrupted) : pending,
        };
    }
}
