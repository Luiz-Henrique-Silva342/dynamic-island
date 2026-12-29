using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using DynamicIsland.Core;
using Microsoft.Win32;
using Windows.Management.Deployment;

namespace DynamicIsland.App;

/// <summary>
/// Vê quem está usando o microfone e a câmera pelas anotações de privacidade do Windows,
/// as mesmas do ícone da barra de tarefas. Nunca abre o microfone nem a câmera.
/// </summary>
/// <param name="root">Onde o Windows guarda as anotações; os testes usam outra chave.</param>
internal sealed class SensorService(string root = SensorService.ConsentStore)
{
    private const string ConsentStore = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";
    private const string DesktopPrograms = "NonPackaged";
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly SensorTracker _tracker = new();
    private readonly Dictionary<string, string> _names = [];

    public event Action<ImmutableList<SensorUse>>? Changed;

    /// <summary>Um app começou a usar o microfone, a câmera ou os dois.</summary>
    public event Action<IslandNotice>? Noticed;

    /// <summary>Use na thread da interface, onde os eventos chegam.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        ImmutableList<SensorUse> shown = [];
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var current = await Task.Run(Read, cancellationToken);
                if (!current.SequenceEqual(shown))
                {
                    shown = current;
                    Changed?.Invoke(current);
                }

                foreach (var app in _tracker.FindStarted(current, DateTimeOffset.UtcNow).GroupBy(use => use.App))
                {
                    Noticed?.Invoke(NoticeFor(app.Key, [.. app.Select(use => use.Kind)]));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Um app sendo desinstalado muda as chaves no meio da leitura; a próxima tenta de novo.
                ErrorLog.WriteOnce(ex);
            }

            await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing
                | ConfigureAwaitOptions.ContinueOnCapturedContext);
        }
    }

    private static IslandNotice NoticeFor(string app, List<SensorKind> kinds) => kinds is [var kind]
        ? new IslandNotice(SensorText.InUse(kind), app, Glyphs.For(kind))
        : new IslandNotice("Câmera e microfone em uso", app, Glyphs.For(SensorKind.Camera));

    private ImmutableList<SensorUse> Read()
    {
        var bootTime = DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
        return [.. ReadUsers("webcam", bootTime).Select(app => new SensorUse(SensorKind.Camera, app))
            .Concat(ReadUsers("microphone", bootTime).Select(app => new SensorUse(SensorKind.Microphone, app)))
            .Distinct()];
    }

    private List<string> ReadUsers(string capability, DateTimeOffset bootTime)
    {
        List<string> users = [];
        using var store = Registry.CurrentUser.OpenSubKey($@"{root}\{capability}");
        using var desktop = store?.OpenSubKey(DesktopPrograms);
        foreach (var family in NamesInUse(store, bootTime))
        {
            users.Add(NameOf(family, NameOfPackage));
        }

        foreach (var key in NamesInUse(desktop, bootTime))
        {
            // Um programa que travou não fecha a própria anotação.
            var path = SensorRecord.ProgramPath(key);
            if (IsRunning(path))
            {
                users.Add(NameOf(path, NameOfProgram));
            }
        }

        return users;
    }

    private static List<string> NamesInUse(RegistryKey? parent, DateTimeOffset bootTime)
    {
        List<string> names = [];
        foreach (var name in parent?.GetSubKeyNames() ?? [])
        {
            using var key = parent!.OpenSubKey(name);
            if (SensorRecord.IsInUse(
                key?.GetValue("LastUsedTimeStart") as long?, key?.GetValue("LastUsedTimeStop") as long?, bootTime))
            {
                names.Add(name);
            }
        }

        return names;
    }

    private static bool IsRunning(string path)
    {
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path));
        foreach (var process in processes)
        {
            process.Dispose();
        }

        return processes.Length > 0;
    }

    private string NameOf(string id, Func<string, string?> find)
    {
        if (!_names.TryGetValue(id, out var name))
        {
            name = find(id) is { Length: > 0 } found ? found : Path.GetFileNameWithoutExtension(id);
            _names[id] = name;
        }

        return name;
    }

    private static string? NameOfProgram(string path) =>
        File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() : null;

    private static string? NameOfPackage(string family) =>
        new PackageManager().FindPackagesForUser("", family).FirstOrDefault()?.DisplayName;
}
