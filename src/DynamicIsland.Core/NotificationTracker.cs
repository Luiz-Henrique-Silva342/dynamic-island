namespace DynamicIsland.Core;

public readonly record struct NotificationKey(uint Id, DateTimeOffset CreatedAt);

/// <summary>
/// Descobre o que é novo entre duas leituras da central de notificações. A primeira
/// leitura é só a base: o que já estava lá não vira aviso ao abrir a ilha.
/// </summary>
public sealed class NotificationTracker
{
    // Chaves nunca saem do conjunto: se uma leitura vier vazia por engano,
    // a seguinte não pode anunciar a central inteira de novo.
    private readonly HashSet<NotificationKey> _known = [];
    private bool _hasBaseline;

    public IReadOnlyList<NotificationKey> FindNew(IEnumerable<NotificationKey> current)
    {
        ArgumentNullException.ThrowIfNull(current);

        var added = current.Where(_known.Add).OrderBy(key => key.CreatedAt).ToList();
        if (_hasBaseline)
        {
            return added;
        }

        _hasBaseline = true;
        return [];
    }
}
