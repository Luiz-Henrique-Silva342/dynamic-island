using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DynamicIsland.Core;

/// <param name="Id">Identificador do app no Windows (AUMID) ou, sem ele, o caminho do programa.</param>
public sealed record AttentionApp(string Id, string Name);

/// <param name="Unread">O contador do app; nulo se ele só piscou na barra de tarefas.</param>
/// <param name="Window">A janela que piscou; zero quando o sinal foi o contador.</param>
public sealed record AttentionSignal(AttentionApp App, int? Unread, nint Window)
{
    public string Text => Unread switch
    {
        null => "Está pedindo sua atenção",
        1 => "1 não lida",
        _ => $"{Unread} não lidas",
    };
}

/// <summary>Um contador como o Windows guarda, ex.: <c>&lt;badge value="3"/&gt;</c>.</summary>
public static partial class BadgeText
{
    /// <returns>Zero se o contador for só um símbolo, como "available".</returns>
    public static int Parse(string xml) =>
        BadgeValue().Match(xml) is { Success: true } match
            ? int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture)
            : 0;

    [GeneratedRegex("""<badge\b[^>]*\bvalue\s*=\s*["']([0-9]{1,5})["']""")]
    private static partial Regex BadgeValue();
}

/// <summary>
/// Junta os sinais de apps que não mandam notificação ao Windows: o contador que sobe e o
/// botão que pisca na barra de tarefas. Quando a notificação também chega, só ela aparece.
/// </summary>
public sealed class AttentionTracker
{
    /// <summary>Quanto esperar pela notificação do Windows, que diz mais do que estes sinais.</summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    /// <summary>Por quanto tempo uma notificação explica os sinais que vêm depois dela.</summary>
    public static readonly TimeSpan ToastWindow = TimeSpan.FromSeconds(5);

    /// <summary>O botão pisca várias vezes para um só chamado, que acaba após este silêncio.</summary>
    public static readonly TimeSpan FlashQuietPeriod = TimeSpan.FromSeconds(10);

    // Pelo nome: o mesmo app pode notificar com um identificador e piscar com outro.
    private readonly Dictionary<string, DateTimeOffset> _toastedAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _flashedAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (AttentionSignal Signal, DateTimeOffset DueAt)> _pending =
        new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, int>? _unread;

    /// <summary>Uma notificação do Windows chegou deste app.</summary>
    public void Toasted(string appName, DateTimeOffset now)
    {
        _toastedAt[appName] = now;
        _pending.Remove(appName);
    }

    public void Flashed(AttentionApp app, nint window, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(app);

        var isSameCall = _flashedAt.TryGetValue(app.Name, out var last) && now - last < FlashQuietPeriod;
        _flashedAt[app.Name] = now;

        // O contador, se já estiver esperando, diz mais do que o piscar.
        if (!isSameCall && !_pending.ContainsKey(app.Name))
        {
            Enqueue(new AttentionSignal(app, Unread: null, window), now);
        }
    }

    /// <summary>Compara os contadores com a leitura anterior; a primeira é só a base.</summary>
    public void BadgesRead(IReadOnlyDictionary<AttentionApp, int> badges, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(badges);

        var current = badges.ToDictionary(item => item.Key.Id, item => item.Value);
        foreach (var (app, unread) in badges)
        {
            var before = _unread?.GetValueOrDefault(app.Id) ?? unread;
            if (unread > before)
            {
                Enqueue(new AttentionSignal(app, unread, Window: 0), now);
            }
        }

        // Quem leu a mensagem durante a espera não precisa mais do aviso.
        foreach (var (name, (signal, _)) in _pending.ToList())
        {
            if (signal.Unread is not null && current.GetValueOrDefault(signal.App.Id) == 0)
            {
                _pending.Remove(name);
            }
        }

        _unread = current;
    }

    /// <summary>Os sinais que já esperaram o bastante.</summary>
    public ImmutableList<AttentionSignal> TakeDue(DateTimeOffset now)
    {
        ImmutableList<AttentionSignal> due =
            [.. _pending.Values.Where(item => item.DueAt <= now).OrderBy(item => item.DueAt).Select(item => item.Signal)];
        foreach (var signal in due)
        {
            _pending.Remove(signal.App.Name);
        }

        return due;
    }

    private void Enqueue(AttentionSignal signal, DateTimeOffset now)
    {
        if (!_toastedAt.TryGetValue(signal.App.Name, out var toasted) || now - toasted >= ToastWindow)
        {
            // Outra mensagem durante a espera atualiza o número sem adiar o aviso.
            var dueAt = _pending.TryGetValue(signal.App.Name, out var waiting) ? waiting.DueAt : now + SettleTime;
            _pending[signal.App.Name] = (signal, dueAt);
        }
    }
}
