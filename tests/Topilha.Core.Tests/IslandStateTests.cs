using Topilha.Core;

namespace Topilha.Core.Tests;

public sealed class IslandStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly IslandNotice Notice = new("Título", "Corpo", "x");
    private static readonly MediaSnapshot Media =
        new("Faixa", "Artista", true, true, true, true, TimeSpan.Zero, TimeSpan.FromMinutes(3), Now, 1);
    private static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(1);

    [Fact]
    public void Initial_IsCompact() => Assert.Equal(IslandMode.Compact, IslandState.Initial.Mode);

    [Fact]
    public void PointerEntered_ShowsHover() =>
        Assert.Equal(IslandMode.Hover, IslandState.Initial.PointerEntered().Mode);

    [Fact]
    public void Toggled_ExpandsThenCollapses()
    {
        var expanded = IslandState.Initial.Toggled();

        Assert.Equal(IslandMode.Expanded, expanded.Mode);
        Assert.Equal(IslandMode.Compact, expanded.Toggled().Mode);
    }

    [Fact]
    public void Expanded_CollapsesOnlyAfterDelay_WhenPointerLeaves()
    {
        var left = IslandState.Initial.PointerEntered().Toggled().PointerLeft(Now);

        Assert.Equal(IslandMode.Expanded, left.Tick(Now + IslandState.CollapseDelay - Instant).Mode);
        Assert.Equal(IslandMode.Compact, left.Tick(Now + IslandState.CollapseDelay).Mode);
    }

    [Fact]
    public void Expanded_StaysOpen_WhenPointerReturnsBeforeDelay()
    {
        var state = IslandState.Initial.PointerEntered().Toggled().PointerLeft(Now).PointerEntered();

        Assert.Equal(IslandMode.Expanded, state.Tick(Now.AddMinutes(1)).Mode);
    }

    [Fact]
    public void Expanded_StaysOpen_WhenOpenedWithoutPointer() =>
        Assert.Equal(IslandMode.Expanded, IslandState.Initial.Toggled().Tick(Now.AddHours(1)).Mode);

    [Fact]
    public void Notice_ExpiresAfterDuration()
    {
        var state = IslandState.Initial.NoticeArrived(Notice, Now);

        Assert.Equal(IslandMode.Notice, state.Tick(Now + IslandState.NoticeDuration - Instant).Mode);
        Assert.Equal(IslandMode.Compact, state.Tick(Now + IslandState.NoticeDuration).Mode);
    }

    [Fact]
    public void Notice_DoesNotExpire_WhilePointerIsOver()
    {
        var later = Now.AddMinutes(1);
        var state = IslandState.Initial.NoticeArrived(Notice, Now).PointerEntered().Tick(later);
        Assert.Equal(IslandMode.Notice, state.Mode);

        var left = state.PointerLeft(later);
        Assert.Equal(IslandMode.Notice, left.Tick(later).Mode);
        Assert.Equal(IslandMode.Compact, left.Tick(later + IslandState.CollapseDelay).Mode);
    }

    [Fact]
    public void PointerLeft_DoesNotShortenNotice()
    {
        var state = IslandState.Initial.NoticeArrived(Notice, Now).PointerEntered().PointerLeft(Now);

        Assert.Equal(IslandMode.Notice, state.Tick(Now + IslandState.NoticeDuration - Instant).Mode);
    }

    [Fact]
    public void SecondNotice_WaitsAndShortensTheFirst()
    {
        var second = Notice with { Title = "Outro" };
        var state = IslandState.Initial.NoticeArrived(Notice, Now).NoticeArrived(second, Now);

        Assert.Equal(Notice, state.Tick(Now + IslandState.BusyNoticeDuration - Instant).Notice);

        var next = state.Tick(Now + IslandState.BusyNoticeDuration);
        Assert.Equal(second, next.Notice);
        Assert.Empty(next.PendingNotices);
    }

    [Fact]
    public void PriorityNotices_GoAheadOfCommonOnes_InArrivalOrder()
    {
        var state = IslandState.Initial.NoticeArrived(Notice, Now);
        foreach (var (title, isPriority) in new[] { ("a", false), ("P1", true), ("b", false), ("P2", true) })
        {
            state = state.NoticeArrived(new IslandNotice(title, "", "x", IsPriority: isPriority), Now);
        }

        Assert.Equal(["P1", "P2", "a", "b"], state.PendingNotices.Select(item => item.Title));
    }

    [Fact]
    public void FullQueue_DropsOldestCommonNotice()
    {
        var state = IslandState.Initial
            .NoticeArrived(Notice, Now)
            .NoticeArrived(Notice with { Title = "prioritário", IsPriority = true }, Now);
        for (var i = 1; i <= IslandState.MaxPendingNotices; i++)
        {
            state = state.NoticeArrived(Notice with { Title = $"{i}" }, Now);
        }

        Assert.Equal(IslandState.MaxPendingNotices, state.PendingNotices.Count);
        Assert.Equal("prioritário", state.PendingNotices[0].Title);
        Assert.Equal("2", state.PendingNotices[1].Title);
    }

    [Fact]
    public void Notice_WaitsUntilCollapse_WhenIslandIsOpen()
    {
        var open = IslandState.Initial.MediaChanged(Media).Toggled().NoticeArrived(Notice, Now).Tick(Now);
        Assert.Equal(IslandContent.Media, open.Content);

        Assert.Equal(Notice, open.Toggled().Tick(Now).Notice);
    }

    [Fact]
    public void NoticesCleared_DropsCurrentAndPending()
    {
        var state = IslandState.Initial.NoticeArrived(Notice, Now).NoticeArrived(Notice, Now).NoticesCleared();

        Assert.Equal(IslandMode.Compact, state.Tick(Now).Mode);
    }

    [Fact]
    public void NoticesClearedFrom_KeepsOtherApps()
    {
        var chat = Notice with { AppId = "chat" };
        var mail = Notice with { AppId = "mail" };
        var state = IslandState.Initial
            .NoticeArrived(chat, Now)
            .NoticeArrived(chat, Now)
            .NoticeArrived(mail, Now)
            .NoticesClearedFrom("chat")
            .Tick(Now);

        Assert.Equal(mail, state.Notice);
        Assert.Empty(state.PendingNotices);
    }

    [Fact]
    public void Content_FollowsMediaPlayback()
    {
        var playing = IslandState.Initial.MediaChanged(Media);
        var paused = playing.MediaChanged(Media with { IsPlaying = false });

        Assert.Equal(IslandContent.Media, playing.Content);
        Assert.Equal(IslandContent.Media, paused.Content);
        Assert.Equal(IslandContent.Media, paused.PointerEntered().Content);
        Assert.Equal(
            IslandContent.Clock,
            playing.MediaChanged(Media with { IsPlaying = false, CanTogglePlayback = false }).Content);
        Assert.Equal(IslandContent.Media, paused.Toggled().Content);
        Assert.Equal(IslandContent.Clock, paused.MediaChanged(null).Toggled().Content);
    }

    [Fact]
    public void OpeningNotice_ShowsItInsteadOfMedia() =>
        Assert.Equal(
            IslandContent.Notice,
            IslandState.Initial.MediaChanged(Media).NoticeArrived(Notice, Now).Toggled().Content);

    [Fact]
    public void Notices_AreNotReplayed_AfterFullscreen()
    {
        var state = IslandState.Initial
            .NoticeArrived(Notice, Now)
            .NoticeArrived(Notice, Now)
            .FullscreenChanged(true)
            .NoticeArrived(Notice, Now)
            .FullscreenChanged(false);

        Assert.Equal(IslandMode.Compact, state.Tick(Now).Mode);
    }

    [Fact]
    public void KeptNotices_WaitForFullscreenToEnd()
    {
        var before = Notice with { Title = "antes", IsKept = true };
        var during = Notice with { Title = "durante", IsKept = true };
        var hidden = IslandState.Initial
            .NoticeArrived(before, Now)
            .NoticeArrived(Notice, Now)
            .FullscreenChanged(true)
            .NoticeArrived(during, Now)
            .Tick(Now.AddMinutes(1));
        Assert.Equal(IslandMode.Hidden, hidden.Mode);
        Assert.Null(hidden.Notice);

        var back = hidden.FullscreenChanged(false).Tick(Now.AddHours(1));
        Assert.Equal(before, back.Notice);
        Assert.Equal(during, Assert.Single(back.PendingNotices));
        Assert.Empty(hidden.NoticesCleared().PendingNotices);
    }

    [Fact]
    public void Collapsing_DismissesNotice()
    {
        var state = IslandState.Initial.NoticeArrived(Notice, Now).Toggled().Toggled();

        Assert.Null(state.Notice);
        Assert.Equal(IslandMode.Compact, state.Mode);
    }

    [Fact]
    public void Fullscreen_HidesAndComesBackCompact()
    {
        var hidden = IslandState.Initial.PointerEntered().Toggled().FullscreenChanged(true);

        Assert.Equal(IslandMode.Hidden, hidden.Mode);
        Assert.Equal(IslandMode.Compact, hidden.FullscreenChanged(false).Mode);
    }

    [Fact]
    public void Notice_StaysHidden_DuringFullscreen() =>
        Assert.Equal(IslandMode.Hidden, IslandState.Initial.FullscreenChanged(true).NoticeArrived(Notice, Now).Mode);

    [Fact]
    public void LeavingFullscreen_KeepsIslandHidden_WhenUserHidIt()
    {
        var state = IslandState.Initial.HiddenByUserChanged(true).FullscreenChanged(true).FullscreenChanged(false);

        Assert.Equal(IslandMode.Hidden, state.Mode);
    }

    [Fact]
    public void Tick_ReturnsSameInstance_WhenNothingChanges()
    {
        var state = IslandState.Initial;

        Assert.Same(state, state.Tick(Now));
    }

    [Fact]
    public void Layout_IsDefinedForEveryMode()
    {
        foreach (var mode in Enum.GetValues<IslandMode>())
        {
            foreach (var content in Enum.GetValues<IslandContent>())
            {
                foreach (var hasSites in new[] { false, true })
                {
                    foreach (var jobs in new[] { 0, 1, 3, 9 })
                    {
                        var layout = IslandLayout.For(mode, content, hasSites, hasUnread: hasSites, jobs);
                        Assert.True(layout.Radius * 2 <= layout.Height);
                        Assert.True(layout.Height <= IslandLayout.MaxHeight);
                    }
                }
            }
        }
    }
}
