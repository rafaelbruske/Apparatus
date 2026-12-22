using Apparatus.Core.Settings;

namespace Apparatus.Core.Tests;

public sealed class UpdateSettingsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("apparatus-updates-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SettingsStore Load(string json)
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, json);
        return new SettingsStore(path);
    }

    [Fact]
    public void TheAutomaticCheckIsOffUntilTheUserTurnsItOn()
    {
        Assert.False(new AppSettings().CheckUpdates);
        Assert.Equal(UpdateSchedule.Daily, new AppSettings().UpdateCheckFrequency);
    }

    [Fact]
    public void AFirstUseIsOneWithoutASettingsFile()
    {
        Assert.True(new SettingsStore(Path.Combine(_dir, "none.json")).StartedWithoutFile);
        Assert.False(Load("{}").StartedWithoutFile);
        Assert.False(Load("not json").StartedWithoutFile);   // a damaged file is still a sign of earlier use
    }

    [Theory]
    [InlineData("https://github.com/rafaelbruske/Apparatus")]
    [InlineData("https://github.com/someone/fork")]
    public void AGithubSourceChosenBefore_KeepsTheAutomaticCheckOn(string source) =>
        Assert.True(Load($$"""{ "UpdateSource": "{{source}}" }""").Current.CheckUpdates);

    [Theory]
    [InlineData("")]
    [InlineData("D:/releases")]
    [InlineData("https://example.com/apparatus")]
    public void AnyOtherOldSource_LeavesTheAutomaticCheckOff(string source) =>
        Assert.False(Load($$"""{ "UpdateSource": "{{source}}" }""").Current.CheckUpdates);

    [Fact]
    public void TheOldSourceIsNotWrittenAgain()
    {
        var store = Load("""{ "UpdateSource": "https://github.com/rafaelbruske/Apparatus" }""");
        store.Update(store.Current.Clone());

        var saved = File.ReadAllText(Path.Combine(_dir, "settings.json"));
        Assert.DoesNotContain("\"UpdateSource\"", saved);
        Assert.Contains("\"CheckUpdates\": true", saved);
    }
}
