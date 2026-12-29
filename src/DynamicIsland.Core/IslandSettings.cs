using System.Collections.Immutable;

namespace DynamicIsland.Core;

public enum AppRule
{
    Normal,
    Priority,
    Muted,
}

/// <param name="Name">Nome exibido, guardado para o menu listar o app mesmo sem notificações dele.</param>
public sealed record AppPreference(string Name, AppRule Rule);

public sealed record IslandSettings
{
    public static IslandSettings Default { get; } = new();

    public bool SilentMode { get; init; }

    public bool ShowMedia { get; init; } = true;
    public bool ShowSites { get; init; } = true;
    public bool ShowDownloads { get; init; } = true;
    public bool ShowCommands { get; init; } = true;
    public bool ShowPrints { get; init; } = true;
    public bool ShowSensors { get; init; } = true;
    public bool ShowDevices { get; init; } = true;
    public bool ShowAttention { get; init; } = true;

    /// <summary>Nulo até a pessoa arrastar a ilha.</summary>
    public IslandPosition? Position { get; init; }

    /// <summary>Só os apps com regra diferente de <see cref="AppRule.Normal"/>, por identificador.</summary>
    public ImmutableDictionary<string, AppPreference> Apps { get; init; } =
        ImmutableDictionary<string, AppPreference>.Empty;

    public AppRule RuleFor(string appId) => Apps.TryGetValue(appId, out var app) ? app.Rule : AppRule.Normal;

    public bool ShouldShow(string appId) => !SilentMode && RuleFor(appId) != AppRule.Muted;

    public bool Shows(JobKind kind) => kind switch
    {
        JobKind.Download => ShowDownloads,
        JobKind.Command => ShowCommands,
        JobKind.Print => ShowPrints,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public IslandSettings WithRule(string appId, string name, AppRule rule) => this with
    {
        Apps = rule == AppRule.Normal ? Apps.Remove(appId) : Apps.SetItem(appId, new AppPreference(name, rule)),
    };
}
