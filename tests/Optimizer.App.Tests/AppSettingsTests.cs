using System.IO;
using Optimizer.App.Services;

namespace Optimizer.App.Tests;

/// <summary>
/// The settings file's defaults: a first start gets the simpler view of the lists, a file saved by an earlier version
/// keeps the view it had. Only files in a temp folder are read and written.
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASavedChoiceStays(bool on) =>
        Assert.Equal(on, AppSettings.Load(Settings($$"""{ "TechnicalDetails": {{(on ? "true" : "false")}} }""")).TechnicalDetails);
}
