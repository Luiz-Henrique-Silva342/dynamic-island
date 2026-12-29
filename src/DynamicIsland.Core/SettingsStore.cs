using System.Text.Json;
using System.Text.Json.Serialization;

namespace DynamicIsland.Core;

/// <summary>Guarda as configurações em um arquivo JSON legível.</summary>
public sealed class SettingsStore(string filePath)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private bool _needsBackup;

    /// <exception cref="JsonException">O conteúdo do arquivo não é válido.</exception>
    /// <remarks>
    /// Se a leitura falhar, o próximo <see cref="Save"/> antes copia o arquivo para ".invalid",
    /// para que voltar ao padrão não apague as regras da pessoa.
    /// </remarks>
    public IslandSettings Load()
    {
        if (!File.Exists(filePath))
        {
            return IslandSettings.Default;
        }

        _needsBackup = true;
        var settings = JsonSerializer.Deserialize<IslandSettings>(File.ReadAllText(filePath), Options);
        if (settings is null || settings.Apps.Values.Any(app => app?.Name is null))
        {
            throw new JsonException("O arquivo de configurações está incompleto.");
        }

        _needsBackup = false;
        return settings;
    }

    public void Save(IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);

        if (_needsBackup)
        {
            File.Copy(filePath, filePath + ".invalid", overwrite: true);
            _needsBackup = false;
        }

        // Troca de uma vez: uma queda no meio da gravação não deixa o arquivo pela metade.
        var temporary = filePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        File.Move(temporary, filePath, overwrite: true);
    }
}
