namespace DynamicIsland.Core;

/// <summary>Tamanho da pílula, em unidades independentes de DPI.</summary>
public readonly record struct IslandLayout(double Width, double Height, double Radius)
{
    public const int MaxJobRows = 3;
    public const double JobRowHeight = 36;

    /// <summary>A maior altura possível, que a janela precisa comportar.</summary>
    public const double MaxHeight = MediaHeader + (MaxJobRows * JobRowHeight) + 48;

    private const double ClockHeader = 104;
    private const double MediaHeader = 164;

    /// <param name="hasSites">Há sites conectados, que ganham uma linha na ilha aberta.</param>
    /// <param name="hasUnread">Há não lidas, que ganham um contador ao lado do relógio.</param>
    /// <param name="jobCount">Trabalhos em andamento, que ganham uma linha cada até o limite.</param>
    /// <param name="sensorCount">Usos do microfone e da câmera, que dividem as linhas com os trabalhos.</param>
    public static IslandLayout For(
        IslandMode mode, IslandContent content, bool hasSites, bool hasUnread, int jobCount, int sensorCount = 0)
    {
        var compactWidth = content is IslandContent.Media || hasUnread || jobCount > 0 ? 172 : 132;
        var rowCount = jobCount + sensorCount;
        var jobsHeight = JobRows(rowCount) * JobRowHeight;
        return (mode, content) switch
        {
            (IslandMode.Hidden, _) => new(60, 30, 15),
            (IslandMode.Compact, _) => new(compactWidth, 30, 15),
            (IslandMode.Hover, _) => new(compactWidth + 16, 34, 17),
            (IslandMode.Notice, _) => new(360, 64, 32),
            (IslandMode.Expanded, IslandContent.Notice) => new(400, 168, 36),
            (IslandMode.Expanded, _) when rowCount > 0 =>
                new(400, JobsTop(content) + jobsHeight + (hasSites ? 48 : 16), 36),
            (IslandMode.Expanded, IslandContent.Media) => new(400, hasSites ? 212 : 168, 36),
            (IslandMode.Expanded, _) => new(400, hasSites ? 158 : 148, 36),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        };
    }

    public static int JobRows(int jobCount) => Math.Min(jobCount, MaxJobRows);

    /// <summary>Onde começa a lista de trabalhos, abaixo da mídia ou do relógio.</summary>
    public static double JobsTop(IslandContent content) => content is IslandContent.Media ? MediaHeader : ClockHeader;
}
