namespace DynamicIsland.Core.Tests;

public sealed class IslandPlacementTests
{
    private static readonly ScreenRect Screen = new(0, 0, 1920, 1032);

    // Monitor à esquerda do principal, com coordenadas negativas e escala de 150%.
    private static readonly ScreenRect Second = new(-2560, 200, 0, 1600);

    [Fact]
    public void Default_IsTopCenter() =>
        Assert.Equal(new IslandPlacement(740, 0, 0, false), IslandPlacement.For(IslandPosition.Default, Screen, 1));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(0.03, 0.4)]
    [InlineData(0.9, 0.7)]
    public void IslandStaysOnScreen_InEverySize(double x, double y)
    {
        foreach (var (area, scale) in new[] { (Screen, 1.0), (Second, 1.5) })
        {
            var placement = IslandPlacement.For(new IslandPosition("", x, y), area, scale);
            foreach (var layout in new[]
            {
                IslandLayout.For(IslandMode.Compact, IslandContent.Clock, false, false, 0),
                IslandLayout.For(IslandMode.Hover, IslandContent.Media, true, true, 3),
                IslandLayout.For(IslandMode.Expanded, IslandContent.Media, true, true, 3),
            })
            {
                var center = placement.Left + ((IslandPlacement.WindowWidth / 2) + placement.OffsetFor(layout.Width)) * scale;
                Assert.InRange(center - (layout.Width / 2 * scale), area.Left, area.Right);
                Assert.InRange(center + (layout.Width / 2 * scale), area.Left, area.Right);

                var top = placement.OpensUpward
                    ? placement.Top + ((IslandPlacement.WindowHeight - IslandPlacement.Margin - layout.Height) * scale)
                    : placement.Top + (IslandPlacement.Margin * scale);
                Assert.InRange(top, area.Top, area.Bottom);
                Assert.InRange(top + (layout.Height * scale), area.Top, area.Bottom);
            }
        }
    }

    [Fact]
    public void ClosedIsland_IsExactlyWhereItWasDropped()
    {
        var position = IslandPlacement.PositionAt("m", -2000, 700, Second, 1.5);
        var (centerX, top) = IslandPlacement.PillAt(position, Second, 1.5);

        Assert.Equal(-2000, centerX, 6);
        Assert.Equal(700, top, 6);
        var placement = IslandPlacement.For(position, Second, 1.5);
        Assert.Equal(-2000, placement.Left + ((220 + placement.OffsetFor(188)) * 1.5), 6);
    }

    [Fact]
    public void Drop_IsKeptInsideTheScreen_AndSnapsToCenter()
    {
        Assert.Equal(new IslandPosition("m", 1, 0), IslandPlacement.PositionAt("m", 9000, -500, Screen, 1));
        Assert.Equal(0.5, IslandPlacement.PositionAt("m", 975, 0, Screen, 1).X);
        Assert.NotEqual(0.5, IslandPlacement.PositionAt("m", 985, 0, Screen, 1).X);
    }

    [Fact]
    public void InvalidOrTinyValues_DoNotBreakPlacement()
    {
        var placement = IslandPlacement.For(new IslandPosition("", double.NaN, 7), new ScreenRect(0, 0, 300, 200), 2);

        Assert.Equal(0, placement.Left);
        Assert.Equal(0, placement.OffsetFor(440));
    }
}
