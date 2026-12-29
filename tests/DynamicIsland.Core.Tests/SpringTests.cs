using DynamicIsland.Core;

namespace DynamicIsland.Core.Tests;

public sealed class SpringTests
{
    private static List<double> Run(Spring spring, double target, double damping, int framesPerSecond, double seconds = 1)
    {
        List<double> values = [];
        for (var i = 0; i < framesPerSecond * seconds; i++)
        {
            spring = spring.Step(target, TimeSpan.FromSeconds(1.0 / framesPerSecond), 18, damping);
            values.Add(spring.Value);
        }

        Assert.True(spring.IsSettledAt(target));
        return values;
    }

    [Fact]
    public void FullDamping_NeverPassesTarget() =>
        Assert.All(Run(new Spring(400), 132, damping: 1, 60), value => Assert.True(value >= 132));

    [Fact]
    public void LowDamping_PassesTargetOnlySlightly() =>
        Assert.InRange(Run(new Spring(132), 400, damping: 0.8, 60).Max(), 401, 410);

    [Fact]
    public void Motion_IsTheSameAtAnyFrameRate() =>
        Assert.Equal(Run(new Spring(0), 100, 0.8, 60)[11], Run(new Spring(0), 100, 0.8, 120)[23], tolerance: 1);

    [Fact]
    public void ChangingTarget_KeepsVelocity()
    {
        var frame = TimeSpan.FromSeconds(1.0 / 60);
        var moving = new Spring(132);
        for (var i = 0; i < 5; i++)
        {
            moving = moving.Step(400, frame, 18, 1);
        }

        // Ainda anda para a frente antes de voltar, sem tranco.
        Assert.True(moving.Step(132, TimeSpan.FromMilliseconds(4), 18, 1).Velocity > 0);
    }
}
