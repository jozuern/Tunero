using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Debloat;
using Optimizer.Core.Docs;
using Optimizer.Core.Platform;
using Optimizer.Core.Power;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// The command line's --status, --plan, --allow and --json: what a plan says before anything runs, what --allow covers and
/// what it never does, and the JSON other people's scripts read. Changes go to the fakes of <see cref="AppFixture"/>.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class CommandLineReportTests : IDisposable
{
    private const string Mouse = "input.mouseAccelOff", Extensions = "explorer.fileExtensions";
    private readonly AppFixture _fx = new();
    private readonly string _folder = TestFolders.Create("cli-report");

    public void Dispose()
    {
        _fx.Dispose();
        TestFolders.Delete(_folder);
    }

    private static TweakDefinition Tweak(string id) => TweakCatalog.Current.Get(id)!;

    /// <summary>A change of one value in the fake registry that only its own confirmation can let through.</summary>
    private static TweakDefinition Apart(string id, bool preview = false, bool expert = false, bool antiCheat = false) => new()
    {
        Id = id, Category = "test", Impact = Tweak(Mouse).Impact, Preview = preview, Risk = expert ? Risk.Expert : Risk.Safe, AntiCheatSensitive = antiCheat,
        Actions = [new RegistryAction { Hive = Hive.User, Path = @"Software\TuneroTest", Name = id, Kind = "dword", Value = JsonSerializer.SerializeToElement(1) }],
    };

    private static readonly TweakDefinition Preview = Apart("test.preview", preview: true);
    private static readonly TweakDefinition Expert = Apart("test.expert", expert: true);

    [Fact]
    public void AllowTakesItsThreeNamesAndNamesAnUnknownOne()
    {
        Assert.Equal((new CliAllow(), null), CliAllow.Parse(null));
        Assert.Equal((new CliAllow(Preview: true, RemoveApps: true), null), CliAllow.Parse(" Preview, remove-apps,"));
        Assert.Equal((new CliAllow(Expert: true), "all"), CliAllow.Parse("expert,all"));
    }

    /// <summary>A change that is both needs both names, and some kinds are never covered.</summary>
    [Fact]
    public void AllowNeverCoversWhatSomebodyHasToSee()
    {
        var all = new CliAllow(true, true, true);
        Assert.True(all.Covers(Preview));
        Assert.True(all.Covers(Expert));
        Assert.False(new CliAllow(Preview: true).Covers(Expert));
        Assert.False(new CliAllow(Expert: true).Covers(Preview));
        var both = Apart("test.both", preview: true, expert: true);
        Assert.False(new CliAllow(Preview: true).Covers(both) || new CliAllow(Expert: true).Covers(both));
        Assert.True(all.Covers(both));
        Assert.False(all.Covers(Apart("test.antiCheat", preview: true, antiCheat: true)));
        foreach (var t in TweakCatalog.Current.Tweaks.Where(t => t.IsBootCritical || t.AntiCheatSensitive || t.Reversibility != Reversibility.Reversible))
            Assert.False(all.Covers(t), t.Id);
        // Whatever the switch leaves to the app says why.
        Assert.All(TweakCatalog.Current.Tweaks.Where(t => !all.Covers(t)), t => Assert.NotEmpty(CliReport.NeedsOf(t)));
    }

    private static ImportPlan Plan() => new([Tweak(Mouse)], [Preview, Expert], 1, 0, 0)
    {
        Profile = CatalogData.Current.Profiles.Profiles.First(p => p.Id == "quiet"),
        Install = [new ImportApp(new AppEntry { Id = "Vendor.App", Name = "Vendor App" }, false)],
        Apps = [new DebloatItem(new AppxEntry { Name = "Contoso.Notes", Title = "Notes" }, new InstalledAppx("Contoso.Notes", "Contoso.Notes_1", "1.0", false), null)],
        Skipped = [new SkippedEntry(TransferPart.Change, Extensions, SkipReason.AlreadySet) { Tweak = Tweak(Extensions) }],
    };

    private static IEnumerable<(string Part, string Id, string Result)> Short(CliReport report) => report.Items.Select(i => (i.Part, i.Id, i.Result));

    [Fact]
    public void APlanNamesEveryEntryWithWhatWouldHappen()
    {
        var report = new CliReport("--plan");
        CommandLineApply.Describe(Plan(), new CliAllow(Preview: true), _ => null, report);
        Assert.Equal(
        [
            ("change", Mouse, "wouldApply"), ("change", Preview.Id, "wouldApply"), ("change", Expert.Id, "needsApp"), ("profile", "quiet", "wouldApply"),
            ("removedApp", "Contoso.Notes", "needsApp"), ("installedApp", "Vendor.App", "needsApp"), ("change", Extensions, "skipped"),
        ], Short(report));
        Assert.Equal(["expert"], report.Items[2].Needs);
        Assert.Equal("alreadySet", report.Items[^1].Reason);
        Assert.Equal(Loc.Instance.Format("Cli_PlanSummary", 2, 3, 1), report.Lines[^1]);

        // What the engine would refuse is said now, not only when it is tried.
        var blocked = new CliReport("--plan");
        CommandLineApply.Describe(Plan(), new CliAllow(RemoveApps: true), t => t.Id == Mouse ? "another change" : null, blocked);
        Assert.Equal(("change", Mouse, "blocked"), Short(blocked).First());
        Assert.Contains(("removedApp", "Contoso.Notes", "wouldRemove"), Short(blocked));
    }

    private Task<int> Apply(ImportPlan plan, CliAllow allow, CliReport report, List<string>? saved = null) =>
        CommandLineApply.ApplyPlanAsync(_fx.Services, _fx.Host.Facts, plan, allow, withoutRestorePoint: true, id => saved?.Add(id), report);

    [Fact]
    public async Task WithoutTheSwitchTheRestIsOnlyNamed()
    {
        var (report, saved) = (new CliReport("--apply"), new List<string>());
        Assert.Equal(CommandLineApply.Done, await Apply(Plan(), new CliAllow(), report, saved));
        Assert.Equal((true, false), (_fx.Services.Store.Exists(Mouse), _fx.Services.Store.Exists(Preview.Id)));
        Assert.Equal(["quiet"], saved);
        Assert.Equal(
        [
            ("change", Mouse, "applied"), ("change", Preview.Id, "needsApp"), ("change", Expert.Id, "needsApp"), ("profile", "quiet", "applied"),
            ("removedApp", "Contoso.Notes", "needsApp"), ("installedApp", "Vendor.App", "needsApp"), ("change", Extensions, "skipped"),
        ], Short(report));
        // Nothing was removed and nothing installed.
        Assert.DoesNotContain(_fx.Pc.Processes.Calls, c => c.Contains("Contoso.Notes", StringComparison.Ordinal) || c.Contains("Vendor.App", StringComparison.Ordinal));
    }

    /// <summary>On a PC an organization manages, its policy stays: the log names the change, and a change that got into the run is refused.</summary>
    [Fact]
    public async Task APolicyOfTheOrganizationIsNamedAndStays()
    {
        const string Ads = "privacy.advertisingIdOff";
        var facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("os.edition", "Professional").Set("device.managed", true);
        var a = Assert.IsType<RegistryAction>(Tweak(Ads).Actions[0]);
        RegistryValue.Write(_fx.Pc.Registry, a.Hive, a.Path, a.Name, a.Kind, "0");
        var file = new TransferFile(ChangeTransfer.FileKind, 1, "", "", DateTimeOffset.Now, [Ads], []);
        var plan = ChangeTransfer.Plan(file, TweakCatalog.Current, facts, new HashSet<string>(), null, t => _fx.Services.Engine.IsLeftToPolicy(t, facts));
        var line = Loc.Instance.Format("Cli_NotAppliedNamed", ChangeRunner.TitleOf(Tweak(Ads), Loc.Instance.Language), Labels.Current.Get(Loc.Instance.Language, TweakEngine.PolicyBlock));

        var report = new CliReport("--apply");
        Assert.Equal(CommandLineApply.Done, await CommandLineApply.ApplyPlanAsync(_fx.Services, facts, plan, new CliAllow(), true, null, report));
        Assert.Equal([line, Loc.Instance.Format("Cli_Summary", 0, 0, 1, 0, 0, 0)], report.Lines);
        Assert.Equal(("change", Ads, "skipped", "setByPolicy"), report.Items.Select(i => (i.Part, i.Id, i.Result, i.Reason)).Single());

        // The recommended list has no plan of a file: there the engine refuses it, and the log says the same.
        var recommended = new CliReport("--apply-recommended");
        await CommandLineApply.ApplyPlanAsync(_fx.Services, facts, new ImportPlan([Tweak(Ads)], [], 0, 0, 0), new CliAllow(), true, null, recommended);
        Assert.Equal([line, Loc.Instance.Format("Cli_Summary", 0, 0, 1, 0, 0, 0)], recommended.Lines);
        Assert.Equal("0", a.Read(_fx.Services.Context)!.Data);
    }

    [Fact]
    public async Task WhatTheSwitchNamesIsAppliedAndSaidToBe()
    {
        var watched = Apart("test.antiCheat", expert: true, antiCheat: true);
        var plan = Plan() with { Together = [], OneByOne = [Preview, Expert, watched] };
        var report = new CliReport("--apply");
        Assert.Equal(CommandLineApply.Done, await Apply(plan, new CliAllow(true, true, true), report));
        Assert.Equal((true, true, false), (_fx.Services.Store.Exists(Preview.Id), _fx.Services.Store.Exists(Expert.Id), _fx.Services.Store.Exists(watched.Id)));
        Assert.Contains(("change", Preview.Id, "applied"), Short(report));
        Assert.Contains(("change", Expert.Id, "applied"), Short(report));
        Assert.Contains(("change", watched.Id, "needsApp"), Short(report));
        // The log says that the switch, and nobody at the PC, let them through.
        Assert.Contains(Loc.Instance.Format("Cli_AllowedBySwitch", ChangeRunner.TitleOf(Preview, Loc.Instance.Language), "preview"), report.Lines);
        Assert.Contains(("removedApp", "Contoso.Notes", "removed"), Short(report));
        // Programs to install stay with the app, whatever the switch says.
        Assert.DoesNotContain(_fx.Pc.Processes.Calls, c => c.Contains("Vendor.App", StringComparison.Ordinal));
    }

    /// <summary>
    /// A file that turns off the password after sleep: nobody sees a question on the command line, so the run leaves the setting
    /// to the app and says what it means. No name of --allow lets it through.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APowerSettingWithAConsequenceStaysInTheApp(bool everything)
    {
        var allow = everything ? new CliAllow(true, true, true) : new CliAllow();
        var power = PowerSettings.Read(_fx.Pc.Power, _fx.Pc.PowerSettings, TweakCatalog.Current, "en")!;
        var password = power.Settings.Single(s => s.Info.Id == FakePowerSettings.Password).Info;
        var file = new TransferFile(ChangeTransfer.FileKind, 1, "", "", DateTimeOffset.Now, [], [])
        {
            Power = [new(password.Group, password.Id, Battery: false, 0), new(FakePowerSettings.Processor, FakePowerSettings.Boost, Battery: false, 2)],
        };
        var plan = ChangeTransfer.Plan(file, TweakCatalog.Current, _fx.Host.Facts, new HashSet<string>(), new TransferTargets(null, null, null) { Power = power });
        var (off, boost) = (PowerSettings.IdFor(password, battery: false), Assert.Single(plan.Together).Id);
        var caution = Labels.Current.Get(Loc.Instance.Language, "powerCaution.noPassword");

        var planned = new CliReport("--plan");
        CommandLineApply.Describe(plan, allow, _ => null, planned);
        Assert.Equal([("change", boost, "wouldApply"), ("change", off, "needsApp")], Short(planned));

        var before = _fx.Pc.Power.ReadAc(_fx.Pc.Power.Active, password.Group, password.Id);
        var applied = new CliReport("--apply");
        Assert.Equal(CommandLineApply.Done, await Apply(plan, allow, applied));
        Assert.Equal([("change", boost, "applied"), ("change", off, "needsApp")], Short(applied));
        Assert.Equal(before, _fx.Pc.Power.ReadAc(_fx.Pc.Power.Active, password.Group, password.Id));
        Assert.False(_fx.Services.Store.Exists(off));

        foreach (var report in new[] { planned, applied })
        {
            Assert.Equal(["caution"], report.Items[1].Needs);
            Assert.Equal(caution, report.Items[1].Text);
            Assert.Contains(report.Lines, l => l.EndsWith(caution, StringComparison.Ordinal));
        }
    }

    /// <summary>What Windows says ends with a period of its own; the sentence around it has one period.</summary>
    [Fact]
    public void AReasonWithAPeriodDoesNotEndInTwo()
    {
        var text = ChangeRunner.UndoneText("Widgets", new RevertResult(false, [], [new ChangeFailure("Access is denied.", Place: @"HKLM\SOFTWARE\Test")]));
        Assert.Equal(Loc.Instance.Format("Result_UndoIncomplete", "Widgets", @"HKLM\SOFTWARE\Test: Access is denied"), text);
    }

    /// <summary>Without what it changes (here: no such service) nothing is applied, and the log does not say that the switch applied it.</summary>
    [Fact]
    public async Task WhatThisPcDoesNotHaveIsNotSaidToBeApplied()
    {
        var absent = new TweakDefinition
        {
            Id = "test.absent", Category = "test", Impact = Tweak(Mouse).Impact, Preview = true,
            Actions = [new ServiceAction { Name = "TuneroTestNoSuchService", StartType = ServiceStart.Disabled }],
        };
        var report = new CliReport("--apply");
        await Apply(Plan() with { Together = [], OneByOne = [absent], Apps = [] }, new CliAllow(true, true, true), report);
        Assert.Contains(report.Items, i => i.Id == absent.Id && i.Result != "applied");
        Assert.DoesNotContain(Loc.Instance.Format("Cli_AllowedBySwitch", ChangeRunner.TitleOf(absent, Loc.Instance.Language), "preview"), report.Lines);
    }

    [Fact]
    public void TheStatusNamesStateOriginAndDefault()
    {
        var report = new CliReport("--status");
        TweakStatus[] states = [.. _fx.Services.Engine.DetectAll([Tweak(Mouse), Tweak(Extensions)], _fx.Host.Facts)];
        CommandLineApply.Describe(states, _ => DefaultMatch.Unknown, report);
        Assert.Equal([Mouse, Extensions], report.Items.Select(i => i.Id));
        Assert.All(report.Items, i => Assert.Equal((false, "unknown"), (i.ByTunero, i.WindowsDefault)));
        Assert.Equal(3, report.Lines.Count);
        // It asks for states and nothing else: no change, no program.
        Assert.Empty(_fx.Services.Store.All());
    }

    /// <summary>A change the user leaves turned back is named as that; a script that only knows the states still reads that it is not in place.</summary>
    [Fact]
    public async Task TheStatusSaysWhatTheUserLeavesTurnedBack()
    {
        var engine = _fx.Services.Engine;
        foreach (var id in new[] { Mouse, Extensions })
        {
            Assert.Equal(ApplyOutcome.Applied, (await engine.ApplyAsync(Tweak(id), _fx.Host.Facts, new ApplyOptions { WithoutRestorePoint = true })).Outcome);
            foreach (var a in Tweak(id).Actions) a.Restore(_fx.Pc.Context, engine.Store.Get(id)!.Entries.Single(e => e.TargetKey == a.TargetKey).Original);
        }
        await _fx.Services.Session.SetLeftAsync([Mouse], left: true);
        var report = new CliReport("--status");
        CommandLineApply.Describe([.. engine.DetectAll([Tweak(Mouse), Tweak(Extensions)], _fx.Host.Facts)], _ => DefaultMatch.Unknown, report);
        Assert.All(report.Items, i => Assert.Equal((true, "revertedByWindows"), (i.ByTunero, i.Result)));
        Assert.Equal([true, null], report.Items.Select(i => i.Left));
        Assert.Single(report.Lines, l => l.Contains(Labels.Current.Get("en", "state.LeftAsIs"), StringComparison.Ordinal));
        var items = JsonNode.Parse(report.ToJson(0, "26300.1000"))!["items"]!.AsArray();
        Assert.Equal([true, false], items.Select(i => i!.AsObject().ContainsKey("left")));
    }

    /// <summary>
    /// The JSON is a contract with scripts (docs/command-line.md, "JSON result"): a field that goes away or changes its meaning
    /// raises the format, and this test with it.
    /// </summary>
    [Fact]
    public void TheJsonKeepsItsShape()
    {
        var report = new CliReport("--plan");
        CommandLineApply.Describe(Plan(), new CliAllow(), _ => null, report);
        var json = JsonNode.Parse(report.ToJson(0, "26300.1000"))!.AsObject();
        Assert.Equal(["kind", "format", "app", "windows", "command", "exitCode", "restart", "messages", "items"], json.Select(p => p.Key));
        Assert.Equal(("tunero-report", 1, "--plan", 0), ((string)json["kind"]!, (int)json["format"]!, (string)json["command"]!, (int)json["exitCode"]!));
        var items = json["items"]!.AsArray();
        Assert.Equal(["part", "id", "title", "result"], items[0]!.AsObject().Select(p => p.Key));
        Assert.Equal(["part", "id", "title", "result", "needs"], items[1]!.AsObject().Select(p => p.Key));
        Assert.Equal(["part", "id", "title", "result", "reason", "text"], items[^1]!.AsObject().Select(p => p.Key));
    }

    /// <summary>The words of the format, which docs/command-line.md lists for whoever reads it.</summary>
    [Fact]
    public void EveryWordOfTheFormatIsDocumented()
    {
        var text = File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "command-line.md"));
        var words = Enum.GetValues<SkipReason>().Select(CliReport.Word)
            .Concat(Enum.GetValues<TransferPart>().Select(CliReport.Word))
            .Concat(["wouldApply", "wouldRemove", "needsApp", "skipped", "removed", "undone", "notUndone", "applied", "blocked", "failed", "nothingToDo"])
            .Concat(["preview", "expert", "boot", "antiCheat", "notReversible", "same", "different", "unknown", CliReport.Kind]);
        Assert.Equal([], words.Where(w => !text.Contains($"`{w}`", StringComparison.Ordinal)));
    }

    /// <summary>
    /// While Tunero looks for a cause, nothing new is applied: a run says so with its own code, before it reads the PC, saves
    /// the profile or removes an app, and a plan says it of each change.
    /// </summary>
    [Fact]
    public async Task ARunDuringTheSearchForACauseChangesNothing()
    {
        var facts = _fx.Host.Facts;
        await _fx.Services.Engine.ApplyAsync(Preview, facts, new ApplyOptions { ExpertMode = true, ContinueWithoutRestorePoint = true });
        await _fx.Services.Session.SearchAsync(s => s.Start(null));
        Assert.True(_fx.Services.Engine.SearchRuns);
        var before = _fx.Services.Store.All().Select(b => b.TweakId).ToList();

        var saved = new List<string>();
        var log = Path.Combine(_folder, "search.json");
        Assert.Equal(CommandLineApply.SearchRuns, await CommandLineApply.ApplyAsync("nowhere.json", _fx.Services, new CliLog(log, Json: true), true, null, null, saved.Add));
        Assert.Contains(Loc.Instance["Cli_SearchRuns"], JsonNode.Parse(await File.ReadAllTextAsync(log))!["messages"]!.AsArray().Select(m => (string)m!));
        Assert.Equal(CommandLineApply.SearchRuns, await CommandLineApply.ApplyRecommendedAsync(_fx.Services, "gaming", null, [], [], null, true));
        Assert.Empty(saved);
        Assert.Equal(before, _fx.Services.Store.All().Select(b => b.TweakId));
        Assert.NotNull(CommandLineApply.BlockOf(_fx.Services, facts, Tweak(Mouse)));
    }

    /// <summary>A typo in --allow stops both runs before the file or the PC is read, and the result says so as JSON.</summary>
    [Fact]
    public async Task AnUnknownNameInAllowStopsTheRun()
    {
        var log = Path.Combine(_folder, "result.json");
        Assert.Equal(CommandLineApply.UnknownSection, await CommandLineApply.ApplyAsync("nowhere.json", null!, new CliLog(log, Json: true), false, "previews"));
        var json = JsonNode.Parse(await File.ReadAllTextAsync(log))!;
        Assert.Equal((CommandLineApply.UnknownSection, "--apply"), ((int)json["exitCode"]!, (string)json["command"]!));
        Assert.Contains("previews", (string)json["messages"]![0]!, StringComparison.Ordinal);
        Assert.Equal(CommandLineApply.UnknownSection, await CommandLineApply.PlanAsync("nowhere.json", null!, null, "boot"));
    }

    [Fact]
    public async Task APlanOfNoFileSaysSo() =>
        Assert.Equal(CommandLineApply.InvalidFile, await CommandLineApply.PlanAsync(Path.Combine(_folder, "missing.json"), _fx.Services, null));
}
