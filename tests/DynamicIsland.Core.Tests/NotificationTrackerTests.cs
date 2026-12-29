namespace DynamicIsland.Core.Tests;

public sealed class NotificationTrackerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly NotificationKey Old = new(1, Now);
    private static readonly NotificationKey First = new(2, Now.AddSeconds(1));
    private static readonly NotificationKey Second = new(3, Now.AddSeconds(2));

    private readonly NotificationTracker _tracker = new();

    [Fact]
    public void FirstRead_IsOnlyABaseline() => Assert.Empty(_tracker.FindNew([Old]));

    [Fact]
    public void NewNotifications_AreReportedOnce_OldestFirst()
    {
        _tracker.FindNew([Old]);

        Assert.Equal([First, Second], _tracker.FindNew([Second, Old, First]));
        Assert.Empty(_tracker.FindNew([Second, Old, First]));
    }

    [Fact]
    public void ReusedId_IsNew_WhenCreatedLater()
    {
        _tracker.FindNew([Old]);
        var reused = Old with { CreatedAt = Now.AddMinutes(1) };

        Assert.Equal([reused], _tracker.FindNew([reused]));
    }

    [Fact]
    public void EmptyRead_DoesNotMakeOldNotificationsNewAgain()
    {
        _tracker.FindNew([Old]);
        _tracker.FindNew([]);

        Assert.Empty(_tracker.FindNew([Old]));
    }

    [Fact]
    public void EmptyBaseline_StillReportsTheFirstNotification()
    {
        _tracker.FindNew([]);

        Assert.Equal([First], _tracker.FindNew([First]));
    }
}
