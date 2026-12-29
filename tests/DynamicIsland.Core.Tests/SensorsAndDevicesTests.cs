using DynamicIsland.Core;

namespace DynamicIsland.Core.Tests;

public sealed class SensorsAndDevicesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly SensorUse Discord = new(SensorKind.Microphone, "Discord");
    private static readonly Device Phones = new("AN01", DeviceKind.Headset);
    private static readonly Device Keyboard = new("Akko", DeviceKind.Keyboard);

    [Theory]
    [InlineData(10, 0L, true)]
    [InlineData(10, 5L, false)]
    [InlineData(-10, 0L, false)]
    [InlineData(null, null, false)]
    public void Sensor_IsInUse_OnlyWhileOpenSinceBoot(int? startMinutes, long? stop, bool expected)
    {
        long? start = startMinutes is { } minutes ? Now.AddMinutes(minutes).ToFileTime() : null;
        Assert.Equal(expected, SensorRecord.IsInUse(start, stop, bootTime: Now));
    }

    [Fact]
    public void ProgramPath_ComesFromKeyName() =>
        Assert.Equal(@"C:\Apps\a b.exe", SensorRecord.ProgramPath("C:#Apps#a b.exe"));

    [Fact]
    public void Sensor_AlreadyInUseAtStart_IsNotAnnounced() =>
        Assert.Empty(new SensorTracker().FindStarted([Discord], Now));

    [Fact]
    public void Sensor_IsAnnouncedOnce_AndAgainOnlyAfterQuietPeriod()
    {
        var tracker = new SensorTracker();
        tracker.FindStarted([], Now);

        Assert.Equal([Discord], tracker.FindStarted([Discord], Now));
        Assert.Empty(tracker.FindStarted([Discord], Now.AddMinutes(30)));
        Assert.Empty(tracker.FindStarted([], Now.AddMinutes(30).AddSeconds(1)));
        Assert.Empty(tracker.FindStarted([Discord], Now.AddMinutes(30).AddSeconds(5)));
        Assert.Empty(tracker.FindStarted([], Now.AddMinutes(31)));
        Assert.Equal([Discord], tracker.FindStarted([Discord], Now.AddMinutes(32)));
    }

    [Theory]
    [InlineData(DeviceKind.Headset, "Communication.Headset.Bluetooth", "Audio")]
    [InlineData(DeviceKind.Monitor, "Display.Monitor", "Audio")]
    [InlineData(DeviceKind.Keyboard, "Input.Keyboard", "Input.Mouse")]
    [InlineData(DeviceKind.Storage, "Storage")]
    [InlineData(DeviceKind.Other, "Input")]
    [InlineData(DeviceKind.Other)]
    public void DeviceKind_ComesFromFirstKnownCategory(DeviceKind expected, params string[] categories) =>
        Assert.Equal(expected, Device.KindOf(categories));

    [Fact]
    public void DeviceChanges_DescribeWhatLeftAndArrived()
    {
        Dictionary<string, Device> before = new() { ["a"] = Phones };
        Dictionary<string, Device> after = new() { ["b"] = Keyboard };

        Assert.Equal(
            [("AN01", "Desconectado", DeviceKind.Headset), ("Akko", "Conectado", DeviceKind.Keyboard)],
            DeviceChanges.Describe(before, after));
        Assert.Empty(DeviceChanges.Describe(before, before));
    }

    [Fact]
    public void DeviceChanges_GroupManyInOneNotice()
    {
        Dictionary<string, Device> after = new() { ["a"] = Phones, ["b"] = Keyboard };

        var (title, body, _) = Assert.Single(DeviceChanges.Describe(new Dictionary<string, Device>(), after));

        Assert.Equal("2 dispositivos conectados", title);
        Assert.Equal("AN01, Akko", body);
    }

    [Fact]
    public void Sensors_GetRowInExpandedIsland_WithoutWideningThePill()
    {
        var state = IslandState.Initial.SensorsChanged([Discord]);

        Assert.Equal(IslandState.Initial.Layout, state.Layout);
        Assert.True(state.Toggled().Layout.Height > IslandState.Initial.Toggled().Layout.Height);
    }
}
