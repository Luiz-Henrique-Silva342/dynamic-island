using DynamicIsland.Core;

namespace DynamicIsland.Core.Tests;

public sealed class JobsTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static JobReport Report(JobState state, string id = "1") => new(id, "arquivo.zip", state);

    private static Job JobOf(JobKind kind, JobState state, double? progress = null, string detail = "", string place = "") =>
        new("1", kind, "nome", state, progress, detail, place, Now);

    [Fact]
    public void Tracker_ReportsJobThatFinishes_Once()
    {
        var tracker = new JobTracker(JobKind.Download, vanishedMeansDone: false);
        Assert.Single(tracker.Update([Report(JobState.Running)], Now).Active);

        var done = tracker.Update([Report(JobState.Succeeded)], Now.AddSeconds(5));
        Assert.Empty(done.Active);
        Assert.Equal(Now, Assert.Single(done.Results).Job.StartedAt);
        Assert.Empty(tracker.Update([Report(JobState.Succeeded)], Now).Results);
    }

    [Fact]
    public void Tracker_ReportsJobTooQuickToBeSeenRunning()
    {
        var tracker = new JobTracker(JobKind.Download, vanishedMeansDone: false);
        tracker.Update([], Now);

        Assert.Single(tracker.Update([Report(JobState.Succeeded)], Now).Results);
    }

    [Fact]
    public void Tracker_IgnoresWhatWasAlreadyFinishedAtTheStart()
    {
        var tracker = new JobTracker(JobKind.Download, vanishedMeansDone: false);

        Assert.Empty(tracker.Update([Report(JobState.Succeeded)], Now).Results);
        Assert.Empty(tracker.Update([Report(JobState.Succeeded)], Now).Results);
    }

    [Fact]
    public void Tracker_ReportsAgain_WhenFailedJobIsResumed()
    {
        var tracker = new JobTracker(JobKind.Download, vanishedMeansDone: false);
        tracker.Update([Report(JobState.Running)], Now);
        Assert.Equal(JobState.Failed, tracker.Update([Report(JobState.Failed)], Now).Results[0].Job.State);
        tracker.Update([Report(JobState.Running)], Now);

        Assert.Equal(JobState.Succeeded, tracker.Update([Report(JobState.Succeeded)], Now).Results[0].Job.State);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Tracker_TreatsVanishedJobAsDone_OnlyWhenAsked(bool vanishedMeansDone, int expected)
    {
        var tracker = new JobTracker(JobKind.Print, vanishedMeansDone);
        tracker.Update([Report(JobState.Running)], Now);

        var change = tracker.Update([], Now);
        Assert.Empty(change.Active);
        Assert.Equal(expected, change.Results.Count);
    }

    [Fact]
    public void Tracker_IsQuiet_WhenJobIsCanceledAndThenVanishes()
    {
        var tracker = new JobTracker(JobKind.Print, vanishedMeansDone: true);
        tracker.Update([Report(JobState.Running)], Now);

        Assert.Empty(tracker.Update([Report(JobState.Canceled)], Now).Results);
        Assert.Empty(tracker.Update([], Now).Results);
    }

    [Theory]
    [InlineData(JobState.Paused)]
    [InlineData(JobState.NeedsAttention)]
    public void Tracker_IsQuiet_WhenStoppedJobVanishes(JobState state)
    {
        var tracker = new JobTracker(JobKind.Print, vanishedMeansDone: true);
        tracker.Update([Report(state)], Now);

        Assert.Empty(tracker.Update([], Now).Results);
    }

    [Fact]
    public void Tracker_ReportsAttentionOnce_AndKeepsJobActive()
    {
        var tracker = new JobTracker(JobKind.Print, vanishedMeansDone: true);
        var change = tracker.Update([Report(JobState.NeedsAttention)], Now);
        Assert.Single(change.Active);
        Assert.Single(change.Results);

        Assert.Empty(tracker.Update([Report(JobState.NeedsAttention)], Now).Results);
    }

    [Fact]
    public void Board_ShowsMostRecentFirst_AndForgetsRemovedSource()
    {
        var board = new JobBoard();
        board.Set("a", [JobOf(JobKind.Command, JobState.Running) with { Id = "velho" }]);
        board.Set("b", [JobOf(JobKind.Print, JobState.Running) with { Id = "novo", StartedAt = Now.AddSeconds(1) }]);
        Assert.Equal(["novo", "velho"], board.All().Select(job => job.Id));

        board.Remove("b");
        Assert.Equal("velho", Assert.Single(board.All()).Id);
    }

    [Fact]
    public void State_MakesRoomForJobs()
    {
        var job = JobOf(JobKind.Command, JobState.Running);
        var idle = IslandState.Initial;
        var busy = idle.JobsChanged([job]);

        Assert.True(busy.Layout.Width > idle.Layout.Width);
        Assert.True(busy.JobsChanged([job, job]).Toggled().Layout.Height > busy.Toggled().Layout.Height);
        Assert.Equal(
            busy.JobsChanged([job, job, job]).Toggled().Layout,
            busy.JobsChanged([job, job, job, job]).Toggled().Layout);
    }

    [Fact]
    public void Status_DescribesEachSituation()
    {
        var later = Now.AddSeconds(133);

        Assert.Equal("99%", JobText.Status(JobOf(JobKind.Download, JobState.Running, 0.999), later));
        Assert.Equal("12 MB", JobText.Status(JobOf(JobKind.Download, JobState.Running, null, "12 MB"), later));
        Assert.Equal("Pausado", JobText.Status(JobOf(JobKind.Download, JobState.Paused, 0.5), later));
        Assert.Equal("2:13", JobText.Status(JobOf(JobKind.Command, JobState.Running), later));
        Assert.Equal("sem papel", JobText.Status(JobOf(JobKind.Print, JobState.NeedsAttention, null, "sem papel"), later));
    }

    [Fact]
    public void Outcome_DescribesCommands()
    {
        var at = Now.AddSeconds(3723);

        Assert.Equal(
            "Terminou em 1:02:03",
            JobText.Outcome(new JobResult(JobOf(JobKind.Command, JobState.Succeeded), at, 0)));
        Assert.Equal(
            "Falhou com o código 7 após 1:02:03",
            JobText.Outcome(new JobResult(JobOf(JobKind.Command, JobState.Failed), at, 7)));
    }

    [Theory]
    [InlineData(0, "0 KB")]
    [InlineData(5 * 1024 * 1024, "5 MB")]
    [InlineData(1610612736, "1,5 GB")]
    public void Size_UsesReadableUnits(long bytes, string expected) => Assert.Equal(expected, JobText.Size(bytes));

    [Fact]
    public void DownloadProtocol_ReadsDownloads()
    {
        var reports = DownloadProtocol.Parse(
            """{"sites":[],"downloads":[{"id":5,"name":"a.zip","state":"running","received":25,"total":100},{"id":6,"name":"","state":"paused","received":2048,"total":-1}]}""");

        Assert.Equal(
            [
                new JobReport("5", "a.zip", JobState.Running, 0.25, "0 KB"),
                new JobReport("6", "Download", JobState.Paused, null, "2 KB"),
            ],
            reports!);
    }

    [Fact]
    public void DownloadProtocol_AcceptsOldExtension() =>
        Assert.Empty(DownloadProtocol.Parse("""{"sites":[]}""")!);

    [Theory]
    [InlineData("x")]
    [InlineData("[]")]
    [InlineData("""{"downloads":7}""")]
    [InlineData("""{"downloads":[{"id":1}]}""")]
    [InlineData("""{"downloads":[{"id":1,"name":"a","state":"?","received":1,"total":1}]}""")]
    public void DownloadProtocol_RejectsMalformedMessages(string line) => Assert.Null(DownloadProtocol.Parse(line));

    [Fact]
    public void PrintProgress_KeepsLargestTotal_WhenWindowsShrinksIt()
    {
        var progress = new PrintProgress();
        Assert.Null(progress.Update([("1", 0, 100)])["1"]);

        Assert.Equal(0.5, progress.Update([("1", 50, 50)])["1"]);
        Assert.Equal(1, progress.Update([("1", 100, 0)])["1"]);
        progress.Update([]);
        Assert.Null(progress.Update([("1", 5, 0)])["1"]);
    }

    [Fact]
    public void CommandMessage_SurvivesRoundTrip()
    {
        var message = new CommandMessage("npm run build", IsFinished: true, ExitCode: -1);

        Assert.Equal(message, CommandMessage.Parse(message.ToJson()));
        Assert.Null(CommandMessage.Parse("x"));
        Assert.Null(CommandMessage.Parse("null"));
    }

    [Theory]
    [InlineData(PrintJobFlags.None, JobState.Running)]
    [InlineData(PrintJobFlags.Spooling | PrintJobFlags.Printing, JobState.Running)]
    [InlineData(PrintJobFlags.Spooling | PrintJobFlags.Printing | PrintJobFlags.Retained, JobState.Running)]
    [InlineData(PrintJobFlags.Printing | PrintJobFlags.Deleting, JobState.Canceled)]
    [InlineData(PrintJobFlags.Printing | PrintJobFlags.PaperOut, JobState.NeedsAttention)]
    [InlineData(PrintJobFlags.Error | PrintJobFlags.Printed, JobState.Succeeded)]
    [InlineData(PrintJobFlags.Paused, JobState.Paused)]
    public void PrintStatus_PicksTheStateThatMatters(PrintJobFlags flags, JobState expected) =>
        Assert.Equal(expected, PrintJobStatus.Describe(flags).State);
}
