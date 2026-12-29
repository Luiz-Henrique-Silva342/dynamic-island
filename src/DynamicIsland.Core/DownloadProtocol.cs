using System.Collections.Immutable;
using System.Text.Json;

namespace DynamicIsland.Core;

/// <summary>Os downloads, que chegam na mesma mensagem dos sites (ver <see cref="SiteProtocol"/>).</summary>
public static class DownloadProtocol
{
    /// <summary>
    /// Ex.: <c>{"downloads":[{"id":5,"name":"a.zip","state":"running","received":10,"total":100}]}</c>.
    /// </summary>
    /// <returns>Vazio se a extensão for antiga e não informar downloads; nulo se o formato estiver errado.</returns>
    public static ImmutableList<JobReport>? Parse(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.TryGetProperty("downloads", out var downloads)
                ? [.. downloads.EnumerateArray().Select(ReadDownload).DistinctBy(report => report.Id)]
                : [];
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException
            or FormatException)
        {
            return null;
        }
    }

    public static string ShowCommand(int downloadId) => JsonSerializer.Serialize(new { show = downloadId });

    private static JobReport ReadDownload(JsonElement item)
    {
        var received = item.GetProperty("received").GetInt64();
        var total = item.GetProperty("total").GetInt64();
        var state = item.GetProperty("state").GetString() switch
        {
            "running" => JobState.Running,
            "paused" => JobState.Paused,
            "done" => JobState.Succeeded,
            "failed" => JobState.Failed,
            "canceled" => JobState.Canceled,
            var other => throw new FormatException($"Estado de download desconhecido: {other}."),
        };
        return new JobReport(
            $"{item.GetProperty("id").GetInt32()}",
            item.GetProperty("name").GetString() is { Length: > 0 } name ? name : "Download",
            state,
            total > 0 ? Math.Clamp((double)received / total, 0, 1) : null,
            JobText.Size(received));
    }
}
