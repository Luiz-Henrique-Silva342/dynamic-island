namespace DynamicIsland.Core;

/// <param name="Position">Posição no instante <paramref name="UpdatedAt"/>.</param>
/// <param name="Duration">Zero quando o app não informa a duração (transmissões ao vivo, por exemplo).</param>
public sealed record MediaSnapshot(
    string Title,
    string Artist,
    bool IsPlaying,
    bool CanTogglePlayback,
    bool CanGoPrevious,
    bool CanGoNext,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset UpdatedAt,
    double PlaybackRate)
{
    /// <summary>
    /// Fração de 0 a 1 já reproduzida. Os apps só informam a posição de vez em quando,
    /// então o tempo decorrido desde então é somado aqui.
    /// </summary>
    public double ProgressAt(DateTimeOffset now)
    {
        if (Duration <= TimeSpan.Zero)
        {
            return 0;
        }

        var elapsed = IsPlaying ? (now - UpdatedAt) * PlaybackRate : TimeSpan.Zero;
        return Math.Clamp((Position + elapsed) / Duration, 0, 1);
    }
}
