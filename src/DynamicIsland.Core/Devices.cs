using System.Collections.Immutable;

namespace DynamicIsland.Core;

public enum DeviceKind
{
    Other,
    Headset,
    Speaker,
    Keyboard,
    Mouse,
    Gamepad,
    Storage,
    Monitor,
    Phone,
    Camera,
    Printer,
    Network,
}

public sealed record Device(string Name, DeviceKind Kind)
{
    /// <param name="categories">Categorias do Windows, da mais para a menos importante, como "Input.Keyboard".</param>
    public static DeviceKind KindOf(IEnumerable<string> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);

        return categories
            .Select(category => category switch
            {
                _ when category.Contains("Headset") || category.Contains("Headphone") => DeviceKind.Headset,
                _ when category.StartsWith("Audio") => DeviceKind.Speaker,
                _ when category.StartsWith("Input.Keyboard") => DeviceKind.Keyboard,
                _ when category.StartsWith("Input.Mouse") => DeviceKind.Mouse,
                _ when category.StartsWith("Input.Gaming") => DeviceKind.Gamepad,
                _ when category.StartsWith("Storage") => DeviceKind.Storage,
                _ when category.StartsWith("Display") => DeviceKind.Monitor,
                _ when category.StartsWith("Communication.Phone") => DeviceKind.Phone,
                _ when category.StartsWith("Imaging") || category.Contains("Camera") => DeviceKind.Camera,
                _ when category.StartsWith("PrintFax") => DeviceKind.Printer,
                _ when category.StartsWith("Network") => DeviceKind.Network,
                _ => DeviceKind.Other,
            })
            .FirstOrDefault(kind => kind != DeviceKind.Other);
    }
}

/// <summary>O que mudou nos dispositivos entre dois momentos.</summary>
public static class DeviceChanges
{
    /// <returns>Aviso dos que saíram e dos que chegaram; vazio se nada mudou.</returns>
    public static ImmutableList<(string Title, string Body, DeviceKind Kind)> Describe(
        IReadOnlyDictionary<string, Device> before, IReadOnlyDictionary<string, Device> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var notices = ImmutableList.CreateBuilder<(string, string, DeviceKind)>();
        Add([.. before.Where(item => !after.ContainsKey(item.Key)).Select(item => item.Value)], "Desconectado", "desconectados");
        Add([.. after.Where(item => !before.ContainsKey(item.Key)).Select(item => item.Value)], "Conectado", "conectados");
        return notices.ToImmutable();

        // Um hub traz vários de uma vez, e cinco avisos em fila seriam demais.
        void Add(List<Device> devices, string one, string many)
        {
            if (devices is [var device])
            {
                notices.Add((device.Name, one, device.Kind));
            }
            else if (devices.Count > 1)
            {
                var names = string.Join(", ", devices.Select(item => item.Name));
                notices.Add(($"{devices.Count} dispositivos {many}", names, DeviceKind.Other));
            }
        }
    }
}
