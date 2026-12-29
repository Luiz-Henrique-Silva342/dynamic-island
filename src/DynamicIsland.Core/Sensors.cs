using System.Collections.Immutable;

namespace DynamicIsland.Core;

public enum SensorKind
{
    Microphone,
    Camera,
}

/// <summary>Um app que está usando o microfone ou a câmera agora.</summary>
public sealed record SensorUse(SensorKind Kind, string App);

/// <summary>Interpreta o registro de privacidade do Windows, que anota cada uso do microfone e da câmera.</summary>
public static class SensorRecord
{
    /// <param name="start">Último início de uso, em FILETIME; nulo se o app nunca usou.</param>
    /// <param name="stop">Último fim de uso; zero enquanto o uso continua.</param>
    /// <param name="bootTime">Um uso de antes de ligar o PC ficou aberto porque o Windows não teve tempo de fechá-lo.</param>
    public static bool IsInUse(long? start, long? stop, DateTimeOffset bootTime) =>
        start > 0 && stop == 0 && start > bootTime.ToFileTime();

    /// <summary>Programas comuns são anotados pelo caminho, com "#" no lugar de "\".</summary>
    public static string ProgramPath(string keyName)
    {
        ArgumentNullException.ThrowIfNull(keyName);
        return keyName.Replace('#', '\\');
    }
}

/// <summary>Descobre quem começou a usar o microfone ou a câmera entre duas leituras.</summary>
public sealed class SensorTracker
{
    /// <summary>Alguns apps abrem e fecham o microfone sem parar; cada um avisa no máximo uma vez neste tempo.</summary>
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMinutes(1);

    private readonly Dictionary<SensorUse, DateTimeOffset> _lastSeen = [];
    private ImmutableHashSet<SensorUse>? _previous;

    /// <returns>Os usos que merecem aviso. Na primeira leitura, nenhum: já estavam acontecendo.</returns>
    public ImmutableList<SensorUse> FindStarted(ImmutableList<SensorUse> current, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(current);

        ImmutableList<SensorUse> started = _previous is null
            ? []
            : [.. current.Where(use => !_previous.Contains(use)
                && (!_lastSeen.TryGetValue(use, out var seen) || now - seen >= QuietPeriod))];
        foreach (var use in current)
        {
            _lastSeen[use] = now;
        }

        _previous = [.. current];
        return started;
    }
}

public static class SensorText
{
    public static string InUse(SensorKind kind) => kind switch
    {
        SensorKind.Microphone => "Microfone em uso",
        SensorKind.Camera => "Câmera em uso",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
