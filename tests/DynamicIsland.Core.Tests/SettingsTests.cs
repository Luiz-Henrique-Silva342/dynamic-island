using System.Text.Json;

namespace DynamicIsland.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("island-tests").FullName;
    private readonly string _file;
    private readonly SettingsStore _store;

    public SettingsTests()
    {
        _file = Path.Combine(_folder, "nova", "settings.json");
        _store = new SettingsStore(_file);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void ShouldShow_IsFalse_ForMutedAppsAndSilentMode()
    {
        var settings = IslandSettings.Default.WithRule("chat", "Chat", AppRule.Muted);

        Assert.False(settings.ShouldShow("chat"));
        Assert.True(settings.ShouldShow("mail"));
        Assert.False((settings with { SilentMode = true }).ShouldShow("mail"));
    }

    [Fact]
    public void NormalRule_RemovesTheApp() =>
        Assert.Empty(IslandSettings.Default
            .WithRule("chat", "Chat", AppRule.Priority)
            .WithRule("chat", "Chat", AppRule.Normal)
            .Apps);

    [Fact]
    public void Load_ReturnsDefaults_WhenFileIsMissing() => Assert.Same(IslandSettings.Default, _store.Load());

    [Fact]
    public void Load_KeepsNewOptionsOn_WhenFileIsFromOlderVersion()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllText(_file, """{"silentMode":true}""");

        Assert.Equal(IslandSettings.Default with { SilentMode = true }, _store.Load());
    }

    [Fact]
    public void Shows_FollowsEachKindOfJob()
    {
        var settings = IslandSettings.Default with { ShowPrints = false };

        Assert.False(settings.Shows(JobKind.Print));
        Assert.True(settings.Shows(JobKind.Download));
        Assert.True(settings.Shows(JobKind.Command));
    }

    [Fact]
    public void Save_ThenLoad_KeepsPosition()
    {
        var position = new IslandPosition(@"\\.\DISPLAY1", 0.25, 1);
        _store.Save(IslandSettings.Default with { Position = position });

        Assert.Equal(position, _store.Load().Position);
    }

    [Fact]
    public void Save_ThenLoad_KeepsEverything()
    {
        _store.Save((IslandSettings.Default with { SilentMode = true }).WithRule("chat", "Chat", AppRule.Priority));

        var loaded = _store.Load();

        Assert.True(loaded.SilentMode);
        Assert.Equal(new AppPreference("Chat", AppRule.Priority), loaded.Apps["chat"]);
    }

    [Theory]
    [InlineData("{ quebrado")]
    [InlineData("null")]
    [InlineData("""{ "apps": null }""")]
    [InlineData("""{ "apps": { "x": null } }""")]
    [InlineData("""{ "apps": { "x": { "rule": "muted" } } }""")]
    public void InvalidFile_IsRejected_AndCopiedBeforeBeingReplaced(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllText(_file, content);

        Assert.Throws<JsonException>(() => _store.Load());
        _store.Save(IslandSettings.Default);

        Assert.Equal(content, File.ReadAllText(_file + ".invalid"));
    }

    [Fact]
    public void LockedFile_IsNotLost_WhenSavingLater()
    {
        _store.Save(IslandSettings.Default.WithRule("chat", "Chat", AppRule.Muted));
        var original = File.ReadAllText(_file);

        using (new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<IOException>(() => _store.Load());
        }

        _store.Save(IslandSettings.Default);
        Assert.Equal(original, File.ReadAllText(_file + ".invalid"));
    }
}
