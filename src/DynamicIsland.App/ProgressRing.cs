using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.App;

/// <summary>O arco de progresso em volta do ícone, a partir do topo e no sentido horário.</summary>
internal static class ProgressRing
{
    // Um arco completo começaria e terminaria no mesmo ponto, e o WPF não desenharia nada.
    private const double AlmostFull = 0.9999;

    public static Geometry Create(double progress, double diameter, double thickness)
    {
        if (progress <= 0)
        {
            return Geometry.Empty;
        }

        var center = diameter / 2;
        var radius = (diameter - thickness) / 2;
        var angle = Math.Min(progress, AlmostFull) * 2 * Math.PI;
        var end = new Point(center + (radius * Math.Sin(angle)), center - (radius * Math.Cos(angle)));
        var arc = new ArcSegment(
            end, new Size(radius, radius), 0, isLargeArc: angle > Math.PI, SweepDirection.Clockwise, isStroked: true);
        var ring = new PathGeometry([new PathFigure(new Point(center, center - radius), [arc], closed: false)]);
        ring.Freeze();
        return ring;
    }
}
