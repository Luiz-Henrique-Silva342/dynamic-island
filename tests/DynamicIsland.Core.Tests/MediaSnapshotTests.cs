namespace DynamicIsland.Core.Tests;

public sealed class MediaSnapshotTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly MediaSnapshot Playing =
        new("Faixa", "Artista", true, true, true, true, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(100), Now, 1);

    [Fact]
    public void Progress_AdvancesWhilePlaying() =>
        Assert.Equal(0.5, Playing.ProgressAt(Now.AddSeconds(30)), precision: 6);

    [Fact]
    public void Progress_UsesPlaybackRate() =>
        Assert.Equal(0.4, (Playing with { PlaybackRate = 2 }).ProgressAt(Now.AddSeconds(10)), precision: 6);

    [Fact]
    public void Progress_StandsStill_WhenPaused() =>
        Assert.Equal(0.2, (Playing with { IsPlaying = false }).ProgressAt(Now.AddHours(1)), precision: 6);

    [Fact]
    public void Progress_StopsAtTheEnd() => Assert.Equal(1, Playing.ProgressAt(Now.AddHours(1)));

    [Fact]
    public void Progress_IsZero_WhenDurationIsUnknown() =>
        Assert.Equal(0, (Playing with { Duration = TimeSpan.Zero }).ProgressAt(Now));
}
