using DynamicIsland.Core;

namespace DynamicIsland.App;

/// <summary>Símbolos da fonte Segoe Fluent Icons.</summary>
internal static class Glyphs
{
    public const string Bell = "\uEA8F";
    public const string Warning = "\uE7BA";
    public const string Play = "\uE768";
    public const string Pause = "\uE769";

    public static string For(JobKind kind) => kind switch
    {
        JobKind.Download => "\uE896",
        JobKind.Command => "\uE756",
        JobKind.Print => "\uE749",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static string For(SensorKind kind) => kind switch
    {
        SensorKind.Microphone => "\uE720",
        SensorKind.Camera => "\uE722",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static string For(DeviceKind kind) => kind switch
    {
        DeviceKind.Headset => "\uE7F6",
        DeviceKind.Speaker => "\uE7F5",
        DeviceKind.Keyboard => "\uE765",
        DeviceKind.Mouse => "\uE962",
        DeviceKind.Gamepad => "\uE7FC",
        DeviceKind.Storage => "\uE88E",
        DeviceKind.Monitor => "\uE7F4",
        DeviceKind.Phone => "\uE8EA",
        DeviceKind.Camera => "\uE722",
        DeviceKind.Printer => "\uE749",
        DeviceKind.Network => "\uE839",
        _ => "\uE772",
    };
}
