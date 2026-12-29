using System.Collections.Concurrent;
using System.IO;

namespace DynamicIsland.App;

/// <summary>Registra só a exceção; o conteúdo das notificações nunca é gravado.</summary>
internal static class ErrorLog
{
    private static readonly ConcurrentDictionary<string, bool> Reported = new();

    /// <summary>Para falhas que se repetem, como as de uma consulta periódica.</summary>
    public static void WriteOnce(Exception exception)
    {
        if (Reported.TryAdd($"{exception.GetType()} {exception.HResult} {exception.TargetSite}", true))
        {
            Write(exception);
        }
    }

    /// <returns>Onde o erro foi gravado, ou por que não foi.</returns>
    public static string Write(Exception exception)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Folder);
            File.AppendAllText(AppPaths.ErrorLog, $"{DateTimeOffset.Now:O} {exception}{Environment.NewLine}");
            return AppPaths.ErrorLog;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"não foi possível gravar o log ({ex.Message})";
        }
    }
}
