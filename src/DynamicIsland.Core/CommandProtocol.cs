using System.Text.Json;

namespace DynamicIsland.Core;

/// <summary>Uma mensagem do <c>island run</c>: a primeira traz o nome, a última diz como terminou.</summary>
/// <param name="ExitCode">Nulo se o comando foi interrompido com Ctrl+C.</param>
public sealed record CommandMessage(string? Name = null, bool IsFinished = false, int? ExitCode = null)
{
    public string ToJson() => JsonSerializer.Serialize(this);

    /// <returns>Nulo se a linha não seguir o formato.</returns>
    public static CommandMessage? Parse(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<CommandMessage>(line);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public static class CommandProtocol
{
    /// <summary>Os nomes valem para o PC inteiro, então cada usuário do Windows tem o seu.</summary>
    public static string PipeName { get; } =
        $"DynamicIsland.Jobs.{Environment.UserDomainName}.{Environment.UserName}";
}
