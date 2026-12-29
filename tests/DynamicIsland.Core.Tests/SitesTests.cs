using System.Collections.Immutable;

namespace DynamicIsland.Core.Tests;

public sealed class SitesTests
{
    private static readonly Site WhatsApp = Site.All.Single(site => site.Id == "whatsapp");
    private static readonly Site Gmail = Site.All.Single(site => site.Id == "gmail");

    [Fact]
    public void Parse_ReadsKnownSites_InDisplayOrder() =>
        Assert.Equal(
            [new SiteStatus(WhatsApp, 3), new SiteStatus(Gmail, 12)],
            SiteProtocol.Parse("""{"sites":[{"id":"gmail","unread":12},{"id":"outro","unread":1},{"id":"whatsapp","unread":3}]}"""));

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(int.MaxValue, SiteProtocol.MaxUnread)]
    public void Parse_LimitsTheCount(int sent, int expected) =>
        Assert.Equal(expected, SiteProtocol.Parse($$"""{"sites":[{"id":"gmail","unread":{{sent}}}]}""")!.Single().Unread);

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"sites":3}""")]
    [InlineData("""{"sites":[1]}""")]
    [InlineData("""{"sites":[{"id":1,"unread":1}]}""")]
    [InlineData("""{"sites":[{"id":"gmail"}]}""")]
    [InlineData("""{"sites":[{"id":"gmail","unread":1.5}]}""")]
    public void Parse_ReturnsNull_ForInvalidMessages(string line) => Assert.Null(SiteProtocol.Parse(line));

    [Fact]
    public void Board_UsesHighestCount_AndForgetsClosedBrowsers()
    {
        var board = new SiteBoard();
        board.Update(1, [new SiteStatus(WhatsApp, 2), new SiteStatus(Gmail, 9)]);
        board.Update(2, [new SiteStatus(WhatsApp, 5)]);

        Assert.Equal([new SiteStatus(WhatsApp, 5), new SiteStatus(Gmail, 9)], board.Merged());
        Assert.Equal(2, board.ConnectionFor("whatsapp"));

        board.Remove(2);
        Assert.Equal(1, board.ConnectionFor("whatsapp"));

        board.Remove(1);
        Assert.Empty(board.Merged());
        Assert.Null(board.ConnectionFor("whatsapp"));
    }

    [Fact]
    public void State_TotalsUnread()
    {
        var state = IslandState.Initial.SitesChanged([new SiteStatus(WhatsApp, 2), new SiteStatus(Gmail, 9)]);

        Assert.Equal(11, state.TotalUnread);
        Assert.True(state.Layout.Width > IslandState.Initial.Layout.Width);
        Assert.Equal(IslandState.Initial.Layout, state.SitesChanged([new SiteStatus(Gmail, 0)]).Layout);
    }

    [Fact]
    public async Task NativeMessage_RoundTrips_AndEndsWithNull()
    {
        using var stream = new MemoryStream();
        await NativeMessage.WriteAsync(stream, """{"a":"ção"}""", CancellationToken.None);
        stream.Position = 0;

        Assert.Equal("""{"a":"ção"}""", await NativeMessage.ReadAsync(stream, CancellationToken.None));
        Assert.Null(await NativeMessage.ReadAsync(stream, CancellationToken.None));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(NativeMessage.MaxBytes + 1)]
    public async Task NativeMessage_RejectsInvalidLength(int length)
    {
        using var stream = new MemoryStream(BitConverter.GetBytes(length));

        await Assert.ThrowsAsync<InvalidDataException>(() => NativeMessage.ReadAsync(stream, CancellationToken.None));
    }
}
