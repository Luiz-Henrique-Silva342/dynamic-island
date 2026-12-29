using System.Collections.Immutable;
using System.Text.Json;

namespace DynamicIsland.Core;

/// <param name="Color">Cor do contador, em hexadecimal.</param>
public sealed record Site(string Id, string Name, string Color)
{
    /// <summary>Os sites aceitos, na ordem em que aparecem na ilha.</summary>
    public static ImmutableArray<Site> All { get; } =
    [
        new("whatsapp", "WhatsApp", "#30D158"),
        new("gmail", "Gmail", "#FF6961"),
    ];
}

public sealed record SiteStatus(Site Site, int Unread);

/// <summary>Mensagens trocadas com a extensão do navegador, uma por linha.</summary>
public static class SiteProtocol
{
    public const int MaxUnread = 99_999;

    /// <summary>Os nomes valem para o PC inteiro, então cada usuário do Windows tem o seu.</summary>
    public static string PipeName { get; } =
        $"DynamicIsland.Sites.{Environment.UserDomainName}.{Environment.UserName}";

    /// <summary>Ex.: <c>{"sites":[{"id":"gmail","unread":3}]}</c>. Sites desconhecidos são ignorados.</summary>
    /// <returns>Nulo se a mensagem não seguir o formato.</returns>
    public static ImmutableList<SiteStatus>? Parse(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var unreadById = new Dictionary<string, int>();
            foreach (var item in document.RootElement.GetProperty("sites").EnumerateArray())
            {
                unreadById[item.GetProperty("id").GetString() ?? ""] =
                    Math.Clamp(item.GetProperty("unread").GetInt32(), 0, MaxUnread);
            }

            return [.. Site.All
                .Where(site => unreadById.ContainsKey(site.Id))
                .Select(site => new SiteStatus(site, unreadById[site.Id]))];
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException
            or FormatException)
        {
            return null;
        }
    }

    public static string OpenCommand(string siteId) => JsonSerializer.Serialize(new { open = siteId });
}

/// <summary>Junta o que cada navegador conectado informa.</summary>
public sealed class SiteBoard
{
    private readonly Dictionary<int, ImmutableList<SiteStatus>> _byConnection = [];

    public void Update(int connection, ImmutableList<SiteStatus> sites) => _byConnection[connection] = sites;

    public void Remove(int connection) => _byConnection.Remove(connection);

    // Chrome e Edge costumam ter a mesma conta aberta, então vale o maior número, não a soma.
    public ImmutableList<SiteStatus> Merged() =>
        [.. Site.All
            .Select(site => _byConnection.Values.SelectMany(sites => sites).Where(item => item.Site == site).MaxBy(item => item.Unread))
            .OfType<SiteStatus>()];

    /// <summary>O navegador onde o site tem mais não lidas.</summary>
    public int? ConnectionFor(string siteId) =>
        _byConnection
            .SelectMany(entry => entry.Value.Select(item => (Connection: entry.Key, Status: item)))
            .Where(entry => entry.Status.Site.Id == siteId)
            .OrderByDescending(entry => entry.Status.Unread)
            .Select(entry => (int?)entry.Connection)
            .FirstOrDefault();
}
