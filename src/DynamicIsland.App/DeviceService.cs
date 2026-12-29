using System.Windows.Threading;
using DynamicIsland.Core;
using Windows.Devices.Enumeration;

namespace DynamicIsland.App;

/// <summary>Avisa quando um aparelho é ligado ao PC ou retirado dele, por cabo ou Bluetooth.</summary>
internal sealed class DeviceService : IDisposable
{
    private const string OnlyConnected = "System.Devices.Connected:=System.StructuredQueryType.Boolean#True";
    private const string Categories = "System.Devices.CategoryIds";
    private const string IsThisPc = "System.Devices.LocalMachine";

    // O Windows descobre o nome aos poucos, e aparelhos sem fio piscam ao acordar.
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _settling;
    private readonly Dictionary<string, DeviceInformation> _present = [];
    private readonly DeviceWatcher _watcher;
    private Dictionary<string, Device>? _announced;

    public DeviceService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _settling = new DispatcherTimer(SettleTime, DispatcherPriority.Background, (_, _) => Announce(), dispatcher);
        _settling.Stop();

        // Um "contêiner" é o aparelho inteiro: um headset aparece uma vez, e não como cinco dispositivos.
        _watcher = DeviceInformation.CreateWatcher(
            OnlyConnected, [Categories, IsThisPc], DeviceInformationKind.DeviceContainer);
        _watcher.Added += (_, device) => OnUiThread(() => _present[device.Id] = device);
        _watcher.Removed += (_, update) => OnUiThread(() => _present.Remove(update.Id));
        _watcher.Updated += (_, update) => OnUiThread(() =>
        {
            if (_present.TryGetValue(update.Id, out var device))
            {
                device.Update(update);
            }
        });

        // O que já estava ligado ao abrir a ilha não vira aviso.
        _watcher.EnumerationCompleted += (_, _) => dispatcher.BeginInvoke(() => _announced = Current());
    }

    public event Action<IslandNotice>? Noticed;

    public void Start() => _watcher.Start();

    public void Dispose()
    {
        _settling.Stop();
        if (_watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
        {
            _watcher.Stop();
        }
    }

    private void OnUiThread(Action change) => _dispatcher.BeginInvoke(() =>
    {
        change();
        if (_announced is not null)
        {
            _settling.Stop();
            _settling.Start();
        }
    });

    private void Announce()
    {
        _settling.Stop();
        var current = Current();
        foreach (var (title, body, kind) in DeviceChanges.Describe(_announced!, current))
        {
            Noticed?.Invoke(new IslandNotice(title, body, Glyphs.For(kind)));
        }

        _announced = current;
    }

    private Dictionary<string, Device> Current() => _present
        .Where(item => item.Value.Name.Length > 0 && item.Value.Properties.GetValueOrDefault(IsThisPc) is not true)
        .ToDictionary(
            item => item.Key,
            item => new Device(
                item.Value.Name, Device.KindOf(item.Value.Properties.GetValueOrDefault(Categories) as string[] ?? [])));
}
