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

    /// <summary>
    /// The window saves at every switch and waits for it. A file that is write-protected, or that another program has open, costs
    /// no time; what was switched holds for this run and is written with the next save that works.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileThatCannotBeWrittenBlocksNothing(bool writeProtected)
    {
        var path = Settings("""{ "Theme": "Dark" }""");
        var settings = AppSettings.Load(path);
        settings.Theme = "Light";
        if (writeProtected) File.SetAttributes(path, FileAttributes.ReadOnly);
        using (writeProtected ? null : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var fastest = Enumerable.Range(0, 3).Min(_ =>
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                settings.Save(path);
                return watch.ElapsedMilliseconds;
            });
            Assert.True(fastest < 400, $"it waited {fastest} ms");
            Assert.Equal(("Light", "Dark"), (settings.Theme, AppSettings.Load(path).Theme));
        }
        File.SetAttributes(path, FileAttributes.Normal);
        settings.Save(path);
        Assert.Equal("Light", AppSettings.Load(path).Theme);
    }

    /// <summary>The last switch before the window closes has no next save: a failed one is written once more. Nothing else is.</summary>
    [Fact]
    public void AFailedSaveIsMadeUpFor()
    {
        var path = Settings("""{ "Theme": "Dark" }""");
        var settings = AppSettings.Load(path);
        settings.Theme = "Light";
        settings.SaveUnsaved(wait: true);
        Assert.Equal("Dark", AppSettings.Load(path).Theme);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) settings.Save(path);
        settings.SaveUnsaved(wait: true);
        Assert.Equal("Light", AppSettings.Load(path).Theme);
        // Written now: what another copy of the app saves later is not overwritten.
        File.WriteAllText(path, """{ "Theme": "System" }""");
        settings.SaveUnsaved(wait: true);
        Assert.Equal("System", AppSettings.Load(path).Theme);
    }

    /// <summary>The command line saves once and ends, so it waits for whoever reads the file.</summary>
    [Fact]
    public async Task TheCommandLineWaitsForAReader()
    {
        var path = Settings("""{ "Theme": "Dark" }""");
        var settings = AppSettings.Load(path);
        settings.Theme = "Light";
        var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var save = Task.Run(() => settings.Save(path, wait: true));
        // Not Task.Delay: it goes on on a thread of the pool, which under load comes only after the half second the save waits.
        Thread.Sleep(120);
        await reader.DisposeAsync();
        await save;
        Assert.Equal("Light", AppSettings.Load(path).Theme);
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
