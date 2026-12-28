using System.IO;
using System.Text.Json.Nodes;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Setups;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// --set, --undo, --setup, --list and --help: a name or number that cannot be meant stops the run before anything changes,
/// what does not fit this PC is left out by name while the rest runs, and the exit code says so. Changes go to the fakes of
/// <see cref="AppFixture"/>.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class CommandLineNamedTests : IDisposable
{
    private const string Days = "updates.qualityUpdatesWeekLater", Extensions = "explorer.fileExtensions", Office = "office.launchToThisPc", Risky = "security.deviceEncryptionPrevented";
    private readonly AppFixture _fx = new();
    private readonly CliReport _report = new("--set");

    private readonly string _language = Loc.Instance.Language;

    public CommandLineNamedTests()
    {
        Loc.Instance.SetLanguage("en");
        _fx.Host.Facts.Set("os.edition", "Professional").Set("device.managed", false).Set("office.installed", true).Set("anticheat.any", false);
    }

    public void Dispose()
    {
        CommandLineApply.Print = null;
        Loc.Instance.SetLanguage(_language);
        _fx.Dispose();
    }

    private static TweakDefinition Tweak(string id) => TweakCatalog.Current.Get(id)!;

    private IEnumerable<(string Id, string Result)> Results => _report.Items.Select(i => (i.Id, i.Result));

    private bool Changed(string id) => _fx.Services.Store.Get(id) is not null;

    private long? Number(string id) => _fx.Services.Engine.Detect(Tweak(id), _fx.Host.Facts).CurrentValue;

    private Task<int> Set(CliAllow? allow = null, params SetupChange[] changes) =>
        CommandLineApply.SetCoreAsync(_fx.Services, _fx.Host.Facts, changes, allow ?? new CliAllow(), withoutRestorePoint: true, _report);

    // ---------------- --set ----------------

    /// <summary>Each name and number that cannot be meant is said, and the run ends before it even waits for its turn.</summary>
    [Theory]
    [InlineData("explorer.fileExtensions,explorer.fileExtension", CommandLineApply.UnknownName, "explorer.fileExtension\"")]
    [InlineData("updates.qualityUpdatesWeekLater=31", CommandLineApply.NumberRefused, "\"31\"")]
    [InlineData("updates.qualityUpdatesWeekLater=0,explorer.fileExtensions", CommandLineApply.NumberRefused, "\"0\"")]
    [InlineData("updates.qualityUpdatesWeekLater=two", CommandLineApply.NumberRefused, "\"two\"")]
    [InlineData("updates.qualityUpdatesWeekLater=", CommandLineApply.NumberRefused, "1")]
    [InlineData("updates.qualityUpdatesWeekLater=14.5", CommandLineApply.NumberRefused, "14.5")]
    [InlineData("explorer.fileExtensions=1", CommandLineApply.NumberRefused, "explorer.fileExtensions")]
    [InlineData("nothing=5,updates.qualityUpdatesWeekLater=99", CommandLineApply.UnknownName, "\"nothing\"")]
    [InlineData(" , ", CommandLineApply.UnknownName, "")]
    public async Task ANameOrNumberThatCannotBeMeantStopsTheRun(string list, int code, string said)
    {
        var printed = new List<string>();
        CommandLineApply.Print = printed.Add;
        Assert.Equal(code, await CommandLineApply.SetAsync(list, _fx.Services, null, withoutRestorePoint: true));
        Assert.Contains(said, Assert.Single(printed), StringComparison.Ordinal);
        Assert.Empty(_fx.Services.Store.All());
        Assert.Equal(0, _fx.Pc.RestorePoints.Created);
    }

    [Fact]
    public void TheListIsReadWithItsNumbersWhateverTheCase()
    {
        var changes = new List<SetupChange>();
        Assert.Null(CommandLineApply.ReadChanges("Explorer.FileExtensions, updates.qualityUpdatesWeekLater = 21,", TweakCatalog.Current, changes, _report));
        Assert.Equal([new SetupChange(Extensions), new SetupChange(Days, 21)], changes);
        Assert.Empty(_report.Lines);
    }

    /// <summary>Without a number it is the recommended one, as the README says. One that was on with another number kept that, and the run said it was done.</summary>
    [Fact]
    public async Task WithoutANumberItIsTheRecommendedOne()
    {
        await Set(null, new SetupChange(Days, 21));
        _report.Items.Clear();
        var changes = new List<SetupChange>();
        Assert.Null(CommandLineApply.ReadChanges(Days, TweakCatalog.Current, changes, _report));
        Assert.Equal(CommandLineApply.Done, await Set(null, [.. changes]));
        Assert.Equal([(Days, "applied")], Results);
        Assert.Equal(Tweak(Days).RecommendedValue, Number(Days));
    }

    /// <summary>--set changes what it names. A number of the user's own that the setup in use had replaced came back with it.</summary>
    [Fact]
    public async Task SetLeavesTheNumbersOfASetupInUseAlone()
    {
        await Set(null, new SetupChange(Days, 21));
        await CommandLineApply.SwitchCoreAsync(_fx.Services, _fx.Host.Facts, new Setup("Work", [new SetupChange(Days, 3)]), new CliAllow(), withoutRestorePoint: true, _report);
        Assert.Equal((3, 21), (Number(Days), _fx.Services.Store.Get(Days)!.OwnValue));
        _report.Items.Clear();

        Assert.Equal(CommandLineApply.Done, await Set(null, new SetupChange(Extensions)));
        Assert.Equal([(Extensions, "applied")], Results);
        Assert.Equal((3, 21), (Number(Days), _fx.Services.Store.Get(Days)!.OwnValue));
    }

    [Fact]
    public async Task TheNumberIsSetAndSetAgain()
    {
        Assert.Equal(CommandLineApply.Done, await Set(null, new SetupChange(Days, 21), new SetupChange(Extensions)));
        Assert.Equal([(Extensions, "applied"), (Days, "applied")], Results);
        Assert.Equal(21, Number(Days));

        _report.Items.Clear();
        Assert.Equal(CommandLineApply.Done, await Set(null, new SetupChange(Days, 3), new SetupChange(Extensions)));
        Assert.Equal([(Extensions, "skipped"), (Days, "applied")], Results);
        Assert.Equal(3, Number(Days));

        // The last one counts.
        await Set(null, new SetupChange(Days, 5), new SetupChange(Days, 9));
        Assert.Equal(9, Number(Days));
    }

    /// <summary>A change this PC does not have is named, the other one is made, and the code tells the script that not all is as it asked.</summary>
    [Fact]
    public async Task WhatThisPcDoesNotHaveIsNamedAndTheRestRuns()
    {
        var laptop = TweakCatalog.Current.Visible.First(t => t.IsBatchSafe && t.AppliesTo.FormFactor == "laptop");
        Assert.Equal(CommandLineApply.SomeFailed, await Set(null, new SetupChange(laptop.Id), new SetupChange(Extensions)));
        Assert.Equal([(laptop.Id, "skipped"), (Extensions, "applied")], Results);
        Assert.Contains(_report.Lines, l => l.Contains(ChangeRunner.TitleOf(laptop, "en"), StringComparison.Ordinal));
        Assert.True(Changed(Extensions));
    }

    /// <summary>What needs a confirmation of its own stays out without --allow, and with it only what --allow covers.</summary>
    [Fact]
    public async Task ARiskyChangeNeedsAllow()
    {
        Assert.Equal(CommandLineApply.SomeFailed, await Set(new CliAllow(Preview: true), new SetupChange(Risky)));
        Assert.Equal([(Risky, "needsApp")], Results);
        Assert.False(Changed(Risky));

        _report.Items.Clear();
        Assert.Equal(CommandLineApply.Done, await Set(new CliAllow(Preview: true, Expert: true), new SetupChange(Risky)));
        Assert.Equal([(Risky, "applied")], Results);
    }

    [Fact]
    public async Task WithoutARestorePointNothingIsChanged()
    {
        _fx.Pc.RestorePoints.Enabled = false;
        Assert.Equal(CommandLineApply.NoRestorePoint, await CommandLineApply.SetCoreAsync(_fx.Services, _fx.Host.Facts, [new SetupChange(Extensions)], new CliAllow(), false, _report));
        Assert.False(Changed(Extensions));
    }

    /// <summary>The verbs that change something keep to the rules of the others: no change without administrator rights or while the search for a cause runs.</summary>
    [Fact]
    public async Task TheRulesOfTheOtherRunsHold()
    {
        using (var plain = new AppFixture(elevated: false))
        {
            Assert.Equal(CommandLineApply.NotElevated, await CommandLineApply.SetAsync(Extensions, plain.Services, null, true));
            Assert.Equal(CommandLineApply.NotElevated, await CommandLineApply.SetupAsync("play", plain.Services, null, true));
            Assert.Equal(CommandLineApply.NotElevated, await CommandLineApply.UndoAsync(Extensions, plain.Services, null));
        }
        await Set(null, new SetupChange(Extensions));
        await _fx.Services.Session.SearchAsync(s => s.Start(null));
        Assert.Equal(CommandLineApply.SearchRuns, await CommandLineApply.SetAsync(Days, _fx.Services, null, true));
        Assert.Equal(CommandLineApply.SearchRuns, await CommandLineApply.SetupAsync("play", _fx.Services, null, true));
        Assert.Equal(CommandLineApply.UnknownSection, await CommandLineApply.SetAsync(Days, _fx.Services, null, true, "boot"));
        Assert.False(Changed(Days));
    }

    // ---------------- --undo ----------------

    [Fact]
    public async Task UndoTakesBackOnlyWhatItNames()
    {
        await Set(null, new SetupChange(Days, 21), new SetupChange(Extensions));
        var folder = TestFolders.Create("cli-undo");
        var log = Path.Combine(folder, "undo.json");
        // A change that Tunero did not make is no error: it is as it should be.
        Assert.Equal(CommandLineApply.Done, await CommandLineApply.UndoAsync($"{Days},{Office}", _fx.Services, new CliLog(log, Json: true)));
        Assert.Equal((false, true), (Changed(Days), Changed(Extensions)));
        var items = JsonNode.Parse(await File.ReadAllTextAsync(log))!["items"]!.AsArray().Select(i => ((string)i!["id"]!, (string)i["result"]!));
        Assert.Equal([(Office, "nothingToDo"), (Days, "undone")], items);
        TestFolders.Delete(folder);
    }

    [Fact]
    public async Task UndoWithAnUnknownNameUndoesNothing()
    {
        await Set(null, new SetupChange(Extensions));
        Assert.Equal(CommandLineApply.UnknownName, await CommandLineApply.UndoAsync($"{Extensions},explorer.fileExtension", _fx.Services, null));
        Assert.True(Changed(Extensions));
    }

    /// <summary>A change that is in no catalog (a startup entry, a service) is undone by the id its backup has.</summary>
    [Fact]
    public async Task UndoKnowsTheChangesOfNoCatalog()
    {
        var own = new TweakDefinition
        {
            Id = "startup.something-1a2b3c4d", Category = "Startup", Docs = "startup", Impact = Tweak(Extensions).Impact,
            Actions = [new RegistryAction { Hive = Hive.User, Path = @"Software\TuneroTest", Name = "x", Kind = "dword", Value = System.Text.Json.JsonSerializer.SerializeToElement(1) }],
        };
        await _fx.Services.Engine.ApplyAsync(own, _fx.Host.Facts, new ApplyOptions { ContinueWithoutRestorePoint = true });
        Assert.True(Changed(own.Id));
        Assert.Equal(CommandLineApply.Done, await CommandLineApply.UndoAsync(own.Id, _fx.Services, null));
        Assert.False(Changed(own.Id));
    }

    // ---------------- --setup ----------------

    [Fact]
    public void ASetupIsFoundByItsNameAndAStartingPointByItsId()
    {
        var store = new SetupStore(_fx.Services.Store, _fx.Services.Catalog);
        store.Save(new Setup("My evening", [new SetupChange(Extensions)]));
        Assert.Equal("My evening", CommandLineApply.FindSetup("my EVENING", _fx.Services, _report)?.Name);
        Assert.Equal(StarterSetup.Find("play")!.NameIn("en"), CommandLineApply.FindSetup("play", _fx.Services, _report)?.Name);
        // The user's own one of that name comes first.
        store.Save(new Setup("Play", [new SetupChange(Extensions)]));
        Assert.Equal([new SetupChange(Extensions)], CommandLineApply.FindSetup("play", _fx.Services, _report)!.Changes);
        Assert.Empty(_report.Lines);
        Assert.Null(CommandLineApply.FindSetup("Morning", _fx.Services, _report));
        Assert.Contains("My evening", Assert.Single(_report.Lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SwitchingUndoesTheOtherSetupAndNamesWhatDoesNotFit()
    {
        Task<int> Switch(string name, params SetupChange[] changes) =>
            CommandLineApply.SwitchCoreAsync(_fx.Services, _fx.Host.Facts, new Setup(name, changes), new CliAllow(), withoutRestorePoint: true, _report);
        Assert.Equal(CommandLineApply.Done, await Switch("One", new SetupChange(Extensions)));
        _report.Items.Clear();

        // A setup from a newer version, or from a PC with something this one does not have.
        Assert.Equal(CommandLineApply.SomeFailed, await Switch("Two", new SetupChange(Days, 14), new SetupChange("future.change"), new SetupChange("updates.maintenanceWindow", 99)));
        Assert.Equal([("future.change", "skipped"), ("updates.maintenanceWindow", "skipped"), (Extensions, "undone"), (Days, "applied")], Results);
        Assert.Equal((false, true, "Two"), (Changed(Extensions), Changed(Days), _fx.Services.Store.Get(Days)!.Setup));

        // Already like this: nothing to do is done.
        _report.Items.Clear();
        Assert.Equal(CommandLineApply.Done, await Switch("Two", new SetupChange(Days, 14)));
    }

    /// <summary>A setup is one list for different PCs: its change for laptops is named on a desktop, and the switch is done all the same.</summary>
    [Fact]
    public async Task WhatASetupHasForAnotherKindOfPcIsNoFailure()
    {
        var laptop = TweakCatalog.Current.Visible.First(t => t.IsBatchSafe && t.AppliesTo.FormFactor == "laptop");
        var setup = new Setup("Both", [new SetupChange(laptop.Id), new SetupChange(Extensions)]);
        Assert.Equal(CommandLineApply.Done, await CommandLineApply.SwitchCoreAsync(_fx.Services, _fx.Host.Facts, setup, new CliAllow(), withoutRestorePoint: true, _report));
        Assert.Equal([(laptop.Id, "skipped"), (Extensions, "applied")], Results);
        Assert.Contains(_report.Lines, l => l.Contains(ChangeRunner.TitleOf(laptop, "en"), StringComparison.Ordinal));
    }

    /// <summary>No restore point: the other setup is not undone either, also when the new one has only what --allow covers.</summary>
    [Fact]
    public async Task WithoutARestorePointTheOtherSetupStays()
    {
        _fx.Pc.RestorePoints.Enabled = false;
        await CommandLineApply.SwitchCoreAsync(_fx.Services, _fx.Host.Facts, new Setup("One", [new SetupChange(Extensions)]), new CliAllow(), true, _report);
        foreach (var id in new[] { Days, Risky })
        {
            // A new start of the exe: this one was told to go on without.
            var services = new AppServices(_fx.Pc.Context, _fx.Pc.Store, _fx.Services.Elevation, _fx.Pc.RestorePoints, _fx.Pc.ChangeLock, _fx.Services.Os);
            Assert.Equal(CommandLineApply.NoRestorePoint,
                await CommandLineApply.SwitchCoreAsync(services, _fx.Host.Facts, new Setup("Two", [new SetupChange(id)]), new CliAllow(Preview: true, Expert: true), false, _report));
            Assert.Equal((true, false), (Changed(Extensions), Changed(id)));
        }
    }

    // ---------------- --list and --help ----------------

    [Fact]
    public async Task TheListHasWhatAScriptNeeds()
    {
        await Set(null, new SetupChange(Days, 21));
        var states = _fx.Services.Engine.DetectAll([Tweak(Days), Tweak(Extensions)], _fx.Host.Facts);
        var report = new CliReport("--list");
        CommandLineApply.List(states, _ => DefaultMatch.Unknown, report);
        var items = JsonNode.Parse(report.ToJson(0, "26300.1000"))!["items"]!.AsArray();
        Assert.Equal((Days, "applied", 21, 1, 30), ((string)items[0]!["id"]!, (string)items[0]!["result"]!, (int)items[0]!["value"]!, (int)items[0]!["min"]!, (int)items[0]!["max"]!));
        Assert.Equal(("safe", Tweak(Extensions).Restart), ((string)items[1]!["risk"]!, (bool)items[1]!["needsRestart"]!));
        Assert.False(items[1]!.AsObject().ContainsKey("value"));

        // A heading, a line each with the title at the same place, and the count.
        Assert.Equal(5, report.Lines.Count);
        var titles = states.Select(s => ChangeRunner.TitleOf(s.Tweak, "en")).ToList();
        Assert.Equal(report.Lines[1].IndexOf(titles[0], StringComparison.Ordinal), report.Lines[2].IndexOf(titles[1], StringComparison.Ordinal));
        Assert.Contains("21 days (1 to 30 days)", report.Lines[1], StringComparison.Ordinal);
    }

    /// <summary>What is printed goes through a pipe whose encoding nobody knows: only ASCII, and the same content.</summary>
    [Fact]
    public void PrintedJsonHasNoCharacterAPipeCanSpoil()
    {
        var printed = new List<string>();
        CommandLineApply.Print = printed.Add;
        Loc.Instance.SetLanguage("de");
        CommandLineApply.Help(new CliLog(null, Json: true));
        CommandLineApply.Help(null);
        Assert.DoesNotContain(printed[0], c => c > 127);
        Assert.Equal(printed[1].Split("\r\n"), JsonNode.Parse(printed[0])!["messages"]!.AsArray().Select(m => (string)m!));
        Assert.Contains('ü', printed[1]);
    }

    /// <summary>--help prints every verb and switch of the table once, each with its line in both languages.</summary>
    [Fact]
    public void HelpNamesEveryVerbAndSwitch()
    {
        var lines = CommandLineApply.HelpLines();
        foreach (var (usage, name) in CommandLineVerbs.Verbs.Select(v => (v.Usage, v.Name)).Concat(CommandLineVerbs.Switches.Select(s => (s.Usage, s.Name))))
        {
            Assert.Single(lines, l => l.StartsWith($"  {usage}  ", StringComparison.Ordinal));
            // A terminal is 120 characters wide: a longer line wraps into the column of the names.
            foreach (var lang in new[] { "en", "de" }) Assert.InRange(lines[2].IndexOf(Loc.Instance[CommandLineApply.HelpKey("--help")], StringComparison.Ordinal) + Loc.In(lang, CommandLineApply.HelpKey(name)).Length, 1, 119);
            foreach (var lang in new[] { "en", "de" }) Assert.NotEqual(CommandLineApply.HelpKey(name), Loc.In(lang, CommandLineApply.HelpKey(name)));
        }
    }

    /// <summary>The exit code is printed when it says something: the shell shows none for a window program.</summary>
    [Fact]
    public void AFailedRunPrintsItsExitCode()
    {
        var printed = new List<string>();
        CommandLineApply.Print = printed.Add;
        CommandLineApply.RefuseUnknown("--aply", null);
        Assert.Equal($"{Loc.Instance.Format("Cli_UnknownSwitch", "--aply")}\r\n{Loc.Instance.Format("Cli_ExitCode", 14)}", Assert.Single(printed));
        var folder = TestFolders.Create("cli-print");
        var log = Path.Combine(folder, "there.txt");
        File.WriteAllText(log, "the last run");
        Assert.True(CommandLineApply.LogRefused("--set", log, elevated: true));
        Assert.Contains(log, printed[^1], StringComparison.Ordinal);
        TestFolders.Delete(folder);
    }
}
