using System.ComponentModel;
using System.IO;
using System.Security;
using System.Windows;
using DynamicIsland.Core;

namespace DynamicIsland.App;

/// <summary>Liga a tela às configurações: lê sempre o valor atual e aplica cada mudança na hora.</summary>
public sealed class SettingsView(
    Func<IslandSettings> read,
    Action<IslandSettings> change,
    Func<IReadOnlyList<(string Id, AppPreference App)>> listApps) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool StartsWithWindows
    {
        get => Autostart.IsEnabled;
        set
        {
            try
            {
                Autostart.Set(value);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
            {
                ErrorLog.Write(ex);
                MessageBox.Show(
                    $"O Windows não deixou mudar a inicialização.\n\n{ex.Message}",
                    "Dynamic Island", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    public bool SilentMode
    {
        get => read().SilentMode;
        set => change(read() with { SilentMode = value });
    }

    public bool ShowMedia
    {
        get => read().ShowMedia;
        set => change(read() with { ShowMedia = value });
    }

    public bool ShowSites
    {
        get => read().ShowSites;
        set => change(read() with { ShowSites = value });
    }

    public bool ShowDownloads
    {
        get => read().ShowDownloads;
        set => change(read() with { ShowDownloads = value });
    }

    public bool ShowCommands
    {
        get => read().ShowCommands;
        set => change(read() with { ShowCommands = value });
    }

    public bool ShowPrints
    {
        get => read().ShowPrints;
        set => change(read() with { ShowPrints = value });
    }

    public bool ShowSensors
    {
        get => read().ShowSensors;
        set => change(read() with { ShowSensors = value });
    }

    public bool ShowDevices
    {
        get => read().ShowDevices;
        set => change(read() with { ShowDevices = value });
    }

    public bool ShowAttention
    {
        get => read().ShowAttention;
        set => change(read() with { ShowAttention = value });
    }

    public IReadOnlyList<AppRuleView> Apps { get; private set; } = [];

    public bool HasNoApps => Apps.Count == 0;

    /// <summary>Relê a lista de apps. Só ao abrir ou voltar à janela, para não fechar uma lista em uso.</summary>
    public void ReloadApps()
    {
        Apps = [.. listApps().Select(item => new AppRuleView(
            item.App.Name, item.App.Rule, rule => change(read().WithRule(item.Id, item.App.Name, rule))))];
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Apps)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoApps)));
        Refresh();
    }

    /// <summary>Atualiza as opções, que também podem mudar pela bandeja.</summary>
    public void Refresh()
    {
        string[] options =
        [
            nameof(StartsWithWindows), nameof(SilentMode), nameof(ShowMedia), nameof(ShowSites),
            nameof(ShowDownloads), nameof(ShowCommands), nameof(ShowPrints),
            nameof(ShowSensors), nameof(ShowDevices), nameof(ShowAttention),
        ];
        foreach (var option in options)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(option));
        }
    }
}

/// <summary>A regra de notificação de um app.</summary>
public sealed class AppRuleView(string name, AppRule rule, Action<AppRule> change)
{
    private AppRule _rule = rule;

    public string Name { get; } = name;

    // Na ordem de AppRule.
    public IReadOnlyList<string> Rules { get; } = ["Mostrar", "Mostrar com prioridade", "Silenciar"];

    public int SelectedRule
    {
        get => (int)_rule;
        set
        {
            var chosen = (AppRule)value;
            if (Enum.IsDefined(chosen) && chosen != _rule)
            {
                _rule = chosen;
                change(chosen);
            }
        }
    }
}
