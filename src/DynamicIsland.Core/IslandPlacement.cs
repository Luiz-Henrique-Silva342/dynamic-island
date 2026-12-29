namespace DynamicIsland.Core;

/// <summary>
/// Onde a pessoa deixou a ilha: 0 é a borda esquerda (ou de cima) da tela e 1 é a direita (ou de baixo).
/// Frações continuam valendo quando a resolução ou a escala mudam.
/// </summary>
/// <param name="Monitor">Nome do monitor no Windows; vazio para o principal.</param>
public sealed record IslandPosition(string Monitor, double X, double Y)
{
    public static IslandPosition Default { get; } = new("", 0.5, 0);
}

/// <summary>Como pôr a janela, em pixels, para a pílula aparecer no lugar escolhido.</summary>
/// <param name="PillOffset">Distância da pílula ao centro da janela, em unidades independentes de DPI.</param>
/// <param name="OpensUpward">Na metade de baixo da tela, a ilha cresce para cima.</param>
public readonly record struct IslandPlacement(int Left, int Top, double PillOffset, bool OpensUpward)
{
    public const double WindowWidth = 440;
    public const double WindowHeight = 350;

    /// <summary>Espaço entre a pílula e a borda da tela.</summary>
    public const double Margin = 4;

    // A menor pílula, para ela encostar na borda; as maiores deslizam para dentro (OffsetFor).
    private const double PillWidth = 132;
    private const double PillHeight = 30;
    private const double SnapDistance = 20;

    /// <param name="area">Área útil do monitor, em pixels.</param>
    /// <param name="scale">Pixels por unidade; 1,5 na escala de 150%.</param>
    /// <param name="opensUpward">Mantém o lado durante o arraste; nulo para escolher pela posição.</param>
    public static IslandPlacement For(IslandPosition position, ScreenRect area, double scale, bool? opensUpward = null)
    {
        ArgumentNullException.ThrowIfNull(position);

        var range = Range.Of(area, scale);
        var centerX = range.Left + (Fraction(position.X) * range.Width);
        var pillTop = range.Top + (Fraction(position.Y) * range.Height);

        // A janela fica inteira na tela, e a pílula se desloca dentro dela.
        var windowWidth = WindowWidth * scale;
        var left = Math.Max(area.Left, Math.Min(centerX - (windowWidth / 2), area.Right - windowWidth));
        var upward = opensUpward ?? Fraction(position.Y) > 0.5;
        var top = upward
            ? pillTop + ((PillHeight + Margin - WindowHeight) * scale)
            : pillTop - (Margin * scale);
        return new IslandPlacement(
            (int)Math.Round(left),
            (int)Math.Round(top),
            (centerX - left - (windowWidth / 2)) / scale,
            upward);
    }

    /// <summary>Onde está a pílula fechada, em pixels: o centro na horizontal e o topo.</summary>
    public static (double CenterX, double Top) PillAt(IslandPosition position, ScreenRect area, double scale)
    {
        ArgumentNullException.ThrowIfNull(position);

        var range = Range.Of(area, scale);
        return (range.Left + (Fraction(position.X) * range.Width), range.Top + (Fraction(position.Y) * range.Height));
    }

    /// <summary>O inverso de <see cref="PillAt"/>, com um leve ímã no centro da tela.</summary>
    public static IslandPosition PositionAt(string monitor, double centerX, double top, ScreenRect area, double scale)
    {
        var range = Range.Of(area, scale);
        var isNearCenter = Math.Abs(centerX - range.Left - (range.Width / 2)) < SnapDistance * scale;
        return new IslandPosition(
            monitor,
            isNearCenter ? 0.5 : Fraction((centerX - range.Left) / range.Width),
            Fraction((top - range.Top) / range.Height));
    }

    /// <summary>O deslocamento que cabe na janela: quanto mais larga a pílula, mais perto do centro ela fica.</summary>
    public double OffsetFor(double pillWidth)
    {
        var limit = Math.Max(0, ((WindowWidth - pillWidth) / 2) - Margin);
        return Math.Clamp(PillOffset, -limit, limit);
    }

    // O arquivo de configurações pode ter sido editado à mão.
    private static double Fraction(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;

    /// <summary>Por onde a pílula pode andar sem sair da tela.</summary>
    private readonly record struct Range(double Left, double Top, double Width, double Height)
    {
        public static Range Of(ScreenRect area, double scale) => new(
            area.Left + ((Margin + (PillWidth / 2)) * scale),
            area.Top + (Margin * scale),
            Math.Max(1, area.Right - area.Left - (((2 * Margin) + PillWidth) * scale)),
            Math.Max(1, area.Bottom - area.Top - (((2 * Margin) + PillHeight) * scale)));
    }
}
