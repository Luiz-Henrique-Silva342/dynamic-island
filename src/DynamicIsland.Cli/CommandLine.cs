using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace DynamicIsland.Cli;

/// <summary>Encontra o programa e monta a chamada, como o terminal faria.</summary>
internal static partial class CommandLine
{
    private const int MaxLabelWords = 3;
    private static readonly string[] WordsBeforeSecrets =
        ["login", "auth", "token", "pass", "secret", "key"];
    private static readonly string[] Extensions = [".com", ".exe", ".bat", ".cmd"];

    /// <summary>
    /// O nome mostrado na ilha: o programa e as primeiras palavras simples. Opções e o que vier
    /// depois ficam de fora, porque podem conter senhas.
    /// </summary>
    public static string LabelFor(string command, IEnumerable<string> arguments)
    {
        List<string> words = [Path.GetFileNameWithoutExtension(command)];
        foreach (var argument in arguments)
        {
            // Depois de "login" ou "token" costuma vir a própria senha.
            var mayBeSecret = WordsBeforeSecrets.Any(word => words[^1].Contains(word, StringComparison.OrdinalIgnoreCase));
            if (words.Count == MaxLabelWords || mayBeSecret || !PlainWord().IsMatch(argument))
            {
                break;
            }

            words.Add(argument);
        }

        return string.Join(' ', words);
    }

    /// <returns>O caminho completo do programa, ou nulo se ele não existir.</returns>
    public static string? Find(string command, string searchPath)
    {
        var folders = command.AsSpan().ContainsAny('\\', '/', ':')
            ? [Environment.CurrentDirectory]
            : searchPath.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(folder => folder.Trim('"'))
                .Where(Path.IsPathFullyQualified);

        // O npm instala "npm" (para Linux) ao lado de "npm.cmd", então a extensão é obrigatória.
        var hasExtension = Extensions.Contains(Path.GetExtension(command), StringComparer.OrdinalIgnoreCase);
        string[] names = hasExtension ? [command] : [.. Extensions.Select(extension => command + extension)];
        return folders
            .SelectMany(folder => names.Select(name => Path.GetFullPath(name, folder)))
            .FirstOrDefault(File.Exists);
    }

    public static ProcessStartInfo StartInfoFor(string program, IReadOnlyList<string> arguments)
    {
        var isScript = Path.GetExtension(program).ToUpperInvariant() is ".BAT" or ".CMD";
        return isScript
            ? new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ScriptArguments(program, arguments))
            : new ProcessStartInfo(program, arguments);
    }

    /// <summary>
    /// Scripts passam pelo cmd.exe, que daria outro sentido a símbolos como &amp; e %. As aspas e o
    /// truque com %cd% (que vira texto vazio) fazem cada argumento chegar como foi escrito.
    /// </summary>
    internal static string ScriptArguments(string script, IEnumerable<string> arguments)
    {
        var line = new StringBuilder("/e:ON /v:OFF /d /c \"\"").Append(script.Replace("%", "%%cd:~,%", StringComparison.Ordinal)).Append('"');
        foreach (var argument in arguments)
        {
            line.Append(' ');
            AppendScriptArgument(line, argument);
        }

        return line.Append('"').ToString();
    }

    private static void AppendScriptArgument(StringBuilder line, string argument)
    {
        if (argument.AsSpan().ContainsAny('\r', '\n', '\0'))
        {
            throw new ArgumentException("Scripts .cmd e .bat não aceitam argumentos com quebra de linha.");
        }

        if (SafeInScript().IsMatch(argument))
        {
            line.Append(argument);
            return;
        }

        line.Append('"');
        var backslashes = 0;
        foreach (var character in argument)
        {
            // Barras antes de aspas precisam ser dobradas para não escapá-las.
            backslashes = character == '\\' ? backslashes + 1 : backslashes;
            if (character == '"')
            {
                line.Append('\\', backslashes).Append('"');
            }
            else if (character == '%')
            {
                line.Append("%%cd:~,");
            }

            line.Append(character);
            backslashes = character == '\\' ? backslashes : 0;
        }

        line.Append('\\', backslashes).Append('"');
    }

    [GeneratedRegex(@"^[\p{L}\p{N}_./\\][\p{L}\p{N}_.:/\\-]*$")]
    private static partial Regex PlainWord();

    [GeneratedRegex(@"^[A-Za-z0-9_./:\\+-]*[A-Za-z0-9_./:+-]$")]
    private static partial Regex SafeInScript();
}
