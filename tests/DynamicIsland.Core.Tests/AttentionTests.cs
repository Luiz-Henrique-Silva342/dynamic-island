using DynamicIsland.Core;

namespace DynamicIsland.Core.Tests;

public sealed class AttentionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Due = Now + AttentionTracker.SettleTime;
    private static readonly AttentionApp WhatsApp = new("whatsapp!App", "WhatsApp");
    private static readonly AttentionApp Discord = new(@"C:\Apps\Discord.exe", "Discord");

    private readonly AttentionTracker _tracker = new();

    [Theory]
    [InlineData("""<badge value="3"/>""", 3)]
    [InlineData("""<?xml version="1.0"?><badge version='1' value='12' />""", 12)]
    [InlineData("""<badge value="none"/>""", 0)]
    [InlineData("""<badge value="99999999999"/>""", 0)]
    [InlineData("", 0)]
    public void Badge_IsReadFromXml(string xml, int expected) => Assert.Equal(expected, BadgeText.Parse(xml));

    [Fact]
    public void Badge_ThatWasAlreadyThere_IsNotAnnounced()
    {
        Read(WhatsApp, 4);
        Assert.Empty(_tracker.TakeDue(Due));
    }

    [Fact]
    public void Badge_ThatRises_IsAnnouncedOnceAfterSettling()
    {
        ReadNone();
        Read(WhatsApp, 2);

        Assert.Empty(_tracker.TakeDue(Now.AddSeconds(1)));
        Assert.Equal("2 não lidas", Assert.Single(_tracker.TakeDue(Due)).Text);
        Assert.Empty(_tracker.TakeDue(Due.AddMinutes(1)));
    }

    [Fact]
    public void Badge_ThatFalls_IsNotAnnounced()
    {
        Read(WhatsApp, 5);
        Read(WhatsApp, 1);
        Assert.Empty(_tracker.TakeDue(Due));
    }

    [Fact]
    public void Badge_ReadWhileWaiting_CancelsTheNotice()
    {
        ReadNone();
        Read(WhatsApp, 1);
        ReadNone();
        Assert.Empty(_tracker.TakeDue(Due));
    }

    [Fact]
    public void Badge_ThatKeepsRising_ShowsLastNumberWithoutDelay()
    {
        ReadNone();
        Read(WhatsApp, 1);
        _tracker.BadgesRead(new Dictionary<AttentionApp, int> { [WhatsApp] = 3 }, Now.AddSeconds(1.5));
        Assert.Equal(3, Assert.Single(_tracker.TakeDue(Due)).Unread);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void Toast_NearTheSignal_ReplacesIt(int toastSecond)
    {
        ReadNone();
        if (toastSecond < 0)
        {
            _tracker.Toasted("WhatsApp", Now.AddSeconds(toastSecond));
        }

        Read(WhatsApp, 1);
        if (toastSecond > 0)
        {
            _tracker.Toasted("WhatsApp", Now.AddSeconds(toastSecond));
        }

        Assert.Empty(_tracker.TakeDue(Due));
    }

    [Fact]
    public void Toast_LongAgoOrFromAnotherApp_DoesNotHideTheSignal()
    {
        ReadNone();
        _tracker.Toasted("WhatsApp", Now.AddMinutes(-1));
        _tracker.Toasted("Discord", Now);
        Read(WhatsApp, 1);
        Assert.Single(_tracker.TakeDue(Due));
    }

    [Fact]
    public void Flash_IsAnnouncedOnce_WhileItKeepsFlashing()
    {
        _tracker.Flashed(Discord, 7, Now);
        var signal = Assert.Single(_tracker.TakeDue(Due));
        Assert.Equal((nint)7, signal.Window);
        Assert.Null(signal.Unread);

        for (var second = 1; second < 60; second++)
        {
            _tracker.Flashed(Discord, 7, Now.AddSeconds(second));
        }

        Assert.Empty(_tracker.TakeDue(Now.AddSeconds(65)));
        _tracker.Flashed(Discord, 7, Now.AddSeconds(90));
        Assert.Single(_tracker.TakeDue(Now.AddSeconds(92)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BadgeAndFlash_Together_ShowOnlyTheNumber(bool flashFirst)
    {
        ReadNone();
        if (flashFirst)
        {
            _tracker.Flashed(WhatsApp, 7, Now);
        }

        Read(WhatsApp, 1);
        if (!flashFirst)
        {
            _tracker.Flashed(WhatsApp, 7, Now);
        }

        Assert.Equal("1 não lida", Assert.Single(_tracker.TakeDue(Due)).Text);
    }

    private void ReadNone() => _tracker.BadgesRead(new Dictionary<AttentionApp, int>(), Now);

    private void Read(AttentionApp app, int unread) =>
        _tracker.BadgesRead(new Dictionary<AttentionApp, int> { [app] = unread }, Now);
}
