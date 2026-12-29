using DynamicIsland.Core;

namespace DynamicIsland.Core.Tests;

public sealed class FullscreenRuleTests
{
    private static readonly ScreenRect Monitor = new(0, 0, 1920, 1080);

    [Fact]
    public void BorderlessWindowCoveringMonitor_IsFullscreen() =>
        Assert.True(FullscreenRule.IsFullscreen(Monitor, Monitor, hasCaption: false, "Chrome_WidgetWin_1"));

    [Fact]
    public void MaximizedWindowWithCaption_IsNotFullscreen() =>
        Assert.False(FullscreenRule.IsFullscreen(new(-8, -8, 1928, 1088), Monitor, hasCaption: true, "Notepad"));

    [Fact]
    public void WindowLeavingTaskbarVisible_IsNotFullscreen() =>
        Assert.False(FullscreenRule.IsFullscreen(new(0, 0, 1920, 1032), Monitor, hasCaption: false, "App"));

    [Fact]
    public void WindowOnAnotherMonitor_IsNotFullscreen() =>
        Assert.False(FullscreenRule.IsFullscreen(new(1920, 0, 3840, 1080), Monitor, hasCaption: false, "App"));

    [Theory]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("XamlExplorerHostIslandWindow")]
    [InlineData("Windows.UI.Core.CoreWindow")]
    public void ShellWindows_AreNotFullscreen(string className) =>
        Assert.False(FullscreenRule.IsFullscreen(Monitor, Monitor, hasCaption: false, className));
}
