using System.Collections.Immutable;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland.App;

/// <summary>Uma linha da lista de trabalhos na ilha aberta.</summary>
/// <param name="Progress">De 0 a 1; zero quando não dá para saber.</param>
public sealed record JobRow(string Glyph, string Name, string Status, double Progress, bool HasProgress, Brush Color)
{
    public static Brush Track { get; } = CreateBrush("#3A3A3C");

    private static readonly Brush Normal = CreateBrush("#0A84FF");
    private static readonly Brush Attention = CreateBrush("#FF9F0A");
    private static readonly Brush Camera = CreateBrush("#30D158");
    private static readonly Brush Paused = CreateBrush("#8E8E93");

    /// <summary>As linhas que cabem, com o microfone e a câmera primeiro; a última resume o que ficou de fora.</summary>
    public static ImmutableList<JobRow> From(ImmutableList<SensorUse> sensors, ImmutableList<Job> jobs, DateTimeOffset now)
    {
        ImmutableList<JobRow> rows = [.. sensors.Select(From), .. jobs.Select(job => From(job, now))];
        if (rows.Count <= IslandLayout.MaxJobRows)
        {
            return rows;
        }

        const int Shown = IslandLayout.MaxJobRows - 1;
        return [.. rows.Take(Shown), new JobRow("\uE712", $"Mais {rows.Count - Shown} em andamento", "", 0, false, Normal)];
    }

    public static Brush ColorFor(SensorKind kind) => kind == SensorKind.Camera ? Camera : Attention;

    public static Brush ColorFor(JobState state) => state switch
    {
        JobState.NeedsAttention => Attention,
        JobState.Paused => Paused,
        _ => Normal,
    };

    private static JobRow From(SensorUse use) =>
        new(Glyphs.For(use.Kind), use.App, SensorText.InUse(use.Kind), 0, false, ColorFor(use.Kind));

    private static JobRow From(Job job, DateTimeOffset now) => new(
        Glyphs.For(job.Kind),
        job.Name.ReplaceLineEndings(" "),
        JobText.Status(job, now),
        job.Progress ?? 0,
        job.Progress is not null,
        ColorFor(job.State));

    private static SolidColorBrush CreateBrush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
