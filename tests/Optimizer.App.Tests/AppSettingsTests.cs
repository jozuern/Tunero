using System.IO;
using Optimizer.App.Services;

namespace Optimizer.App.Tests;

/// <summary>
/// The settings file's defaults: a first start gets the simpler view of the lists and the check for a new version, a file
/// saved by an earlier version keeps what it had. Only files in a temp folder are read and written.
/// </summary>
public sealed class AppSettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tunero-settings-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Settings(string? json)
    {
        var path = Path.Combine(_folder, "settings.json");
        if (json is not null) File.WriteAllText(path, json);
        return path;
    }

    [Fact]
    public void AFirstStartShowsTheSimplerView() => Assert.False(AppSettings.Load(Settings(null)).TechnicalDetails);

    /// <summary>The switch used to be on by default: a file without the key comes from a time it was on.</summary>
    [Fact]
    public void AFileWithoutTheKeyKeepsTheTechnicalView() => Assert.True(AppSettings.Load(Settings("""{ "Theme": "Dark" }""")).TechnicalDetails);

    /// <summary>The note on the pages that moved in 2.0 is for whoever knew the old ones: a file saved by 1.x, not a first start.</summary>
    [Fact]
    public void OnlyAnUpdateFromBeforeTheMoveShowsTheNote()
    {
        Assert.True(AppSettings.Load(Settings(null)).MovedPagesSeen);
        Assert.False(AppSettings.Load(Settings("""{ "IntroSeen": true }""")).MovedPagesSeen);
        Assert.True(AppSettings.Load(Settings("""{ "MovedPagesSeen": true }""")).MovedPagesSeen);
    }

    [Fact]
    public void AFirstStartChecksForANewVersion() => Assert.True(AppSettings.Load(Settings(null)).CheckForUpdates);

    /// <summary>The check was off by default before 2.0: a file without the key, or one that cannot be read, never turns it on.</summary>
    [Theory]
    [InlineData("""{ "Theme": "Dark" }""")]
    [InlineData("{ not json")]
    public void AnExistingFileNeverTurnsTheCheckOn(string json) => Assert.False(AppSettings.Load(Settings(json)).CheckForUpdates);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASavedChoiceStays(bool on)
    {
        var value = on ? "true" : "false";
        var saved = AppSettings.Load(Settings($$"""{ "TechnicalDetails": {{value}}, "CheckForUpdates": {{value}} }"""));
        Assert.Equal((on, on), (saved.TechnicalDetails, saved.CheckForUpdates));
    }
}
