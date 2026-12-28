using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Apps;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Tweaks;
using Optimizer.Core.Tests;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// What an import shows before it changes anything (the checklist with what is left out by name), what of it is carried out,
/// and the two lists on Changes: what is left to do on this PC, and what to do before it is passed on. All on fakes.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ImportChecklistTests : IDisposable
{
    private const string Mouse = "input.mouseAccelOff", GameMode = "gpu.gameMode", Trim = "storage.trimOn", Extensions = "explorer.fileExtensions";
    private readonly WindowFixture _window = new(Mouse, GameMode, Trim, Extensions);
    private readonly string _folder = TestFolders.Create("import-checklist");

    public void Dispose()
    {
        _window.Dispose();
        TestFolders.Delete(_folder);
    }

    private MainViewModel Vm => _window.Vm;
    private FakeDialogs Dialogs => _window.App.Dialogs;
    private static TweakDefinition Tweak(string id) => TweakCatalog.Current.Get(id)!;
    private bool HasBackup(string id) => _window.App.Services.Store.Exists(id);

    private static readonly TweakDefinition Preview = TweakCatalog.Current.Visible.First(t => t.Preview && t.EffectiveRisk != Risk.Expert);
    private static readonly TweakDefinition Own = Tweak("personalize.taskbarMainDisplayOnly");
    private static readonly TweakDefinition Expert = TweakCatalog.Current.Visible.First(t => t.EffectiveRisk == Risk.Expert);

    private static ImportPlan Plan() => new([Tweak(Mouse), Tweak(GameMode)], [Preview, Expert], 1, 1, 1)
    {
        Existing = new HashSet<string> { GameMode },
        Profile = CatalogData.Current.Profiles.Profiles.First(p => p.Id == "quiet"),
        Install = [new ImportApp(CatalogData.Current.Apps.Apps[0], true), new ImportApp(new AppEntry { Id = "Vendor.App", Name = "Vendor.App" }, false)],
        Skipped =
        [
            new SkippedEntry(TransferPart.Change, Trim, SkipReason.AlreadySet) { Tweak = Tweak(Trim) },
            new SkippedEntry(TransferPart.Change, "made.up", SkipReason.Unknown),
            new SkippedEntry(TransferPart.InstalledApp, "Contoso.Notes", SkipReason.NoWinget),
        ],
    };

    [Fact]
    public void EverythingIsTickedButWhatNeedsAnAnswerOfItsOwn()
    {
        var list = new ImportChecklist(Plan(), new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero), expertMode: false);
        Assert.Equal(["Import_Profile", "Import_Changes", "Import_Existing", "Import_Own", "Import_Install", "Import_Unreviewed"], list.Groups.Select(g => Key(g.Title)));
        Assert.Equal(["quiet", Mouse, GameMode, CatalogData.Current.Apps.Apps[0].Id], list.Rows.Where(r => r.IsChecked).Select(r => r.Key));
        Assert.Equal([Preview.Id, Expert.Id, "Vendor.App"], list.Rows.Where(r => !r.IsChecked).Select(r => r.Key));
        Assert.Equal(Loc.Instance.Format("Import_Count", 4, 7), list.CountText);
        // Why the expert change stands apart, and that Expert mode is off.
        Assert.Contains(Loc.Instance["Import_ExpertOff"], list.Rows.Single(r => r.Key == Expert.Id).Text, StringComparison.Ordinal);

        var chosen = list.Chosen();
        Assert.Equal((2, 0, 1, "quiet"), (chosen.Together.Count, chosen.OneByOne.Count, chosen.Install.Count, chosen.Profile?.Id));

        // The user's ticks decide, both ways.
        foreach (var row in list.Rows) row.IsChecked = row.Key == Preview.Id;
        chosen = list.Chosen();
        Assert.Equal([Preview], chosen.OneByOne);
        Assert.True(chosen.Together.Count == 0 && chosen.Install.Count == 0 && chosen.Profile is null);
        list.Rows.Single(r => r.Key == Preview.Id).IsChecked = false;
        Assert.False(list.CanContinue);
    }

    /// <summary>No password after sleep, in a file from someone else: it is not ticked, and the row says what it means.</summary>
    [Fact]
    public void APowerSettingWithAConsequenceSaysIt()
    {
        var plan = Optimizer.Core.Power.PowerSettings.Read(new FakePower(), new FakePowerSettings(), TweakCatalog.Current, "en")!;
        var password = plan.Settings.Single(s => s.Info.Id == FakePowerSettings.Password);
        var t = Optimizer.Core.Power.PowerSettings.Tweak(password, battery: false, 0)!;
        var row = Assert.Single(new ImportChecklist(new ImportPlan([], [t], 0, 0, 0), null, expertMode: false).Rows.OfType<ImportRow>());
        Assert.False(row.IsChecked);
        Assert.EndsWith("Require a password on wakeup, plugged in", row.Title, StringComparison.Ordinal);
        Assert.Equal(Optimizer.Core.Docs.Labels.Current.Get(Loc.Instance.Language, "powerCaution.noPassword"), row.Text);
    }

    /// <summary>In the sheet of the import it has no tick either, with the consequence as its question, beside others that have theirs.</summary>
    [Fact]
    public void APowerSettingWithAConsequenceAsksInTheSheet() => SingleThread.Run(async () =>
    {
        var pc = _window.App.Pc;
        await Vm.ScanAsync();
        var plan = Optimizer.Core.Power.PowerSettings.Read(pc.Power, pc.PowerSettings, TweakCatalog.Current, "en")!;
        TweakDefinition Setting(Guid id, uint value) => Optimizer.Core.Power.PowerSettings.Tweak(plan.Settings.Single(s => s.Info.Id == id), battery: false, value)!;
        var (password, boost) = (Setting(FakePowerSettings.Password, 0), Setting(FakePowerSettings.Boost, 1));
        Assert.True(password.IsBatchSafe);

        var sheet = (await Vm.Runner.BatchRequestAsync([password, boost], "Import", "")).Sheet!;
        Assert.Equal([boost.Id, password.Id], sheet.Rows.Select(r => r.Tweak.Id));
        Assert.Equal([true, false], sheet.Rows.Select(r => r.IsTicked));
        Assert.Equal((null, Optimizer.Core.Docs.Labels.Current.Get(Loc.Instance.Language, "powerCaution.noPassword")), (sheet.Rows[0].Asks, sheet.Rows[1].Asks));
    });

    /// <summary>
    /// The way from one PC to another: only with its tick the export takes the settings changed one by one, and the import
    /// names each with the value it brings and the one in place, under a heading of its own.
    /// </summary>
    [Fact]
    public void PowerPlanSettingsGoAlongWithTheirTickAndAreNamedBeforeTheImport() => SingleThread.Run(async () =>
    {
        var pc = _window.App.Pc;
        pc.PowerSettings.Describes = true;
        var boost = (pc.Power.Active, FakePowerSettings.Processor, FakePowerSettings.Boost);
        pc.Power.Ac[boost] = 2;
        await Vm.ScanAsync();
        var plan = Optimizer.Core.Power.PowerSettings.Read(pc.Power, pc.PowerSettings, TweakCatalog.Current, "en")!;
        var change = Optimizer.Core.Power.PowerSettings.Tweak(plan.Settings.Single(s => s.Info.Id == FakePowerSettings.Boost), battery: false, 1)!;
        await Vm.Runner.ApplyAsync(change);
        await _window.Settled();
        Assert.Equal(1u, pc.Power.Ac[boost]);

        Dialogs.SaveFile = Path.Combine(_folder, "without.json");
        await Vm.ExportChangesCommand.ExecuteAsync(null);
        Assert.False(File.Exists(Dialogs.SaveFile));
        Vm.ExportPower = true;
        Assert.True(_window.Settings.ExportPower);
        Dialogs.SaveFile = Dialogs.OpenFile = Path.Combine(_folder, "with.json");
        await Vm.ExportChangesCommand.ExecuteAsync(null);
        Assert.Equal([new TransferPower(FakePowerSettings.Processor, FakePowerSettings.Boost, false, 1)], (await ChangeTransfer.ReadFileAsync(Dialogs.OpenFile))!.Power);

        await Vm.Runner.UndoAsync(change);
        await _window.Settled();
        Assert.Equal(2u, pc.Power.Ac[boost]);
        await Vm.ImportChangesCommand.ExecuteAsync(null);
        await _window.Settled();
        var group = Assert.Single(Assert.Single(Dialogs.Imports).Groups);
        Assert.Equal(Loc.Instance["Import_Power"], group.Title);
        var row = Assert.Single(group.Picks.Rows);
        Assert.Equal((change.Id, true, Loc.Instance.Format("Import_PowerValue", "Enabled", "Aggressive")), (row.Key, row.IsChecked, row.Text));
        Assert.Equal(1u, pc.Power.Ac[boost]);
        Assert.True(HasBackup(change.Id));
    });

    /// <summary>A time in the words of the page about the plan: "7200 Seconds (now: 0 Seconds)" had to be worked out.</summary>
    [Fact]
    public void ATimeIsNamedAsOnThePageAboutThePlan()
    {
        var standby = Optimizer.Core.Actions.PowerAliases.Resolve("STANDBYIDLE");
        var info = new Optimizer.Core.Power.PowerSettingInfo(Guid.Empty, standby, "Sleep after", "", false, new(0, uint.MaxValue, 1, "Seconds"), []);
        Assert.Equal((PowerSide.TextOf(true, 7200, Loc.Instance.Language), PowerSide.TextOf(true, 0, Loc.Instance.Language)), (PowerSettingRow.TextOf(info, 7200), PowerSettingRow.TextOf(info, 0)));
        Assert.DoesNotContain("7200", PowerSettingRow.TextOf(info, 7200), StringComparison.Ordinal);
    }

    private static string Key(string title) =>
        new[] { "Import_Profile", "Import_Changes", "Import_Existing", "Import_Own", "Import_Install", "Import_Unreviewed", "Import_Remove" }.First(k => Loc.Instance[k] == title);

    [Fact]
    public void WhatIsLeftOutHasItsNameAndReason()
    {
        var list = new ImportChecklist(Plan(), null, expertMode: true);
        Assert.Equal(
        [
            new SkippedRow(ChangeRunner.TitleOf(Tweak(Trim), Loc.Instance.Language), Loc.Instance["Import_Why_AlreadySet"]),
            new SkippedRow("made.up", Loc.Instance["Import_Why_Unknown"]),
            new SkippedRow("Contoso.Notes", Loc.Instance["Import_Why_NoWinget"]),
        ], list.Skipped);
        // A file without anything for this PC: no list to tick, only the reasons.
        var empty = new ImportChecklist(Plan() with { Together = [], OneByOne = [], Install = [], Profile = null }, null, expertMode: true);
        Assert.Equal((true, true, false), (empty.IsEmpty, empty.HasSkipped, empty.CanContinue));
    }

    /// <summary>Every reason, for every part it can come with, has its words in both languages.</summary>
    [Fact]
    public void EveryReasonHasItsWords()
    {
        foreach (var reason in Enum.GetValues<SkipReason>())
            foreach (var part in Enum.GetValues<TransferPart>())
                foreach (var lang in new[] { "en", "de" })
                {
                    var text = ImportChecklist.ReasonOf(new SkippedEntry(part, "x", reason), lang);
                    Assert.False(string.IsNullOrWhiteSpace(text) || text.StartsWith("Import_", StringComparison.Ordinal), $"{part} {reason} {lang}: {text}");
                }
    }

    /// <summary>The parts run in one order: together, one by one, the profile, removals, installs; each adds its line.</summary>
    [Fact]
    public void TheStepsRunInOrderAndJoinOneLine() => SingleThread.Run(async () =>
    {
        var order = new List<string>();
        MainViewModel.ImportSteps Steps() => new(
            p => { order.Add(p.Id); return new ResultMessage("Profile.", InfoBarSeverity.Success); },
            a => { order.Add("remove"); return Task.FromResult<ResultMessage?>(null); },
            a => { order.Add(string.Join(",", a.Select(x => x.App.Id))); return Task.FromResult<ResultMessage?>(new ResultMessage("Apps.", InfoBarSeverity.Warning)); });
        using var reported = new ReportedResults(Vm.Runner);
        var line = await MainViewModel.ImportAsync(Vm.Runner, Plan() with { Together = [], OneByOne = [] }, "Skipped.", Steps(), reported);
        Assert.Equal(["quiet", $"{CatalogData.Current.Apps.Apps[0].Id},Vendor.App"], order);
        Assert.Equal(new ResultMessage("Profile. Apps. Skipped.", InfoBarSeverity.Warning), line);
    });

    // ---- the whole way through the window ----

    private async Task Import(TransferFile file)
    {
        Dialogs.OpenFile = Path.Combine(_folder, "changes.tunero.json");
        await File.WriteAllTextAsync(Dialogs.OpenFile, ChangeTransfer.Serialize(file));
        await Vm.ImportChangesCommand.ExecuteAsync(null);
        await _window.Settled();
    }

    private static TransferFile FileWith(params string[] ids) =>
        ChangeTransfer.Create(ids, ids.ToHashSet(), TweakCatalog.Current, [], "2.0.0", "26300.1000", profile: "quiet").File;

    [Fact]
    public void OnlyWhatIsTickedIsAppliedAndTheFinishListFollows() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Assert.False(Vm.HasFinishList);
        Dialogs.OnImport = list =>
        {
            list.Rows.Single(r => r.Key == Extensions).IsChecked = false;
            return true;
        };
        await Import(FileWith(Mouse, Extensions));
        Assert.Equal((true, false), (HasBackup(Mouse), HasBackup(Extensions)));
        // The profile of the other PC, as if chosen on the Overview.
        Assert.Equal(("quiet", "quiet"), (Vm.SelectedProfile?.Id, _window.Settings.Profile));
        Assert.True(_window.Settings.FinishListShown);
        Assert.Equal(4, Vm.FinishSteps.Count);
        // Only the user knows about the drivers.
        Assert.Null(Vm.FinishSteps[1].Done);

        Vm.CloseFinishListCommand.Execute(null);
        Assert.False(Vm.HasFinishList);
        Assert.False(_window.Settings.FinishListShown);
    });

    [Fact]
    public void AClosedChecklistChangesNothing() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Dialogs.OnImport = _ => false;
        await Import(FileWith(Mouse, Extensions));
        Assert.Equal((false, false, false), (HasBackup(Mouse), HasBackup(Extensions), Vm.HasFinishList));
        Assert.Equal("gaming", _window.Settings.Profile);
    });

    /// <summary>
    /// Cancel in the window with the changes ends the whole import, also when every one of them has a confirmation of its
    /// own: the profile and the programs of the file still came after it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACancelledChangeWindowEndsTheImport(bool onlyWithTheirOwnConfirmation) => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.Apps.UseWinget(@"C:\Trusted\winget.exe", null);
        Dialogs.OnImport = list =>
        {
            foreach (var row in list.Rows.Where(r => r.Key is Mouse || r.Key == Own.Id)) row.IsChecked = onlyWithTheirOwnConfirmation == (row.Key == Own.Id);
            return true;
        };
        Dialogs.ConfirmApplyResult = null;
        await Import(FileWith(Mouse, Own.Id) with { Installed = [CatalogData.Current.Apps.Apps.First(a => a.Scope != AppScope.User).Id] });
        Assert.Equal([onlyWithTheirOwnConfirmation ? Own.Id : Mouse], Assert.Single(Dialogs.ConfirmApplyRequests).Sheet!.Rows.Select(r => r.Tweak.Id));
        Assert.Equal((false, false, false), (HasBackup(Mouse), HasBackup(Own.Id), Vm.HasFinishList));
        Assert.Equal("gaming", _window.Settings.Profile);
        Assert.DoesNotContain(Loc.Instance["Transfer_InstallTitle"], Dialogs.Asked);
        Assert.Equal(Loc.Instance["Transfer_Cancelled"], Vm.ResultText);
    });

    /// <summary>
    /// The programs of the file: none is installed before the question that names them, and one Tunero has not reviewed is
    /// installed only when the user ticks it.
    /// </summary>
    [Fact]
    public void TheProgramsOfTheFileAreInstalledAfterTheirQuestion() => SingleThread.Run(async () =>
    {
        await Vm.ScanAsync();
        Vm.Apps.UseWinget(@"C:\Trusted\winget.exe", null);
        var runs = new List<string>();
        _window.App.Pc.Processes.StreamHandler = (_, args) =>
        {
            runs.Add(args);
            return (0, []);
        };
        var app = CatalogData.Current.Apps.Apps.First(a => a.Scope != AppScope.User);
        var file = FileWith(Mouse) with { Installed = [app.Id, "Vendor.App"] };
        await Import(file);
        // What is installed here was read first, for the list.
        Assert.Equal([Winget.InstalledArguments, Winget.InstallArguments(app.Id, app.WingetScope, app.InstallerType)], runs);
        Assert.Contains(Loc.Instance["Transfer_InstallTitle"], Dialogs.Asked);
        Assert.DoesNotContain(Dialogs.AskedTexts, t => t.Contains("Vendor.App", StringComparison.Ordinal));

        runs.Clear();
        Dialogs.Answer = false;
        Dialogs.OnImport = list =>
        {
            foreach (var row in list.Rows) row.IsChecked = row.Key == "Vendor.App";
            return true;
        };
        await Import(file);
        Assert.Contains(Loc.Instance.Format("Transfer_InstallUnreviewed", "Vendor.App"), Dialogs.AskedTexts[^1], StringComparison.Ordinal);
        Assert.Equal([Winget.InstalledArguments], runs);
    });

    // ---- the notes of an export ----

    [Fact]
    public void AnExportSaysWhatItTookAndWhatItLeftOut()
    {
        var file = FileWith(Mouse);
        IEnumerable<string> Notes(TransferFile f, int outside, int unknown, bool partly) => MainViewModel.ExportNotes(f, new ExportContent(new ExportSections(), outside, unknown, partly));
        Assert.Empty(Notes(file, 0, 0, false));
        // Not ticked: said, so nobody misses it on the other PC.
        Assert.Equal([Loc.Instance.Format("Transfer_ExistingLeftOut", 5)], Notes(file, 5, 2, false));
        var all = file with { Existing = [GameMode, Trim], Installed = ["Valve.Steam"] };
        Assert.Equal([Loc.Instance.Format("Transfer_WithExisting", 2), Loc.Instance.Format("Transfer_DefaultUnknown", 1), Loc.Instance.Format("Transfer_Programs", 1)], Notes(all, 2, 1, false));
        Assert.Equal(Loc.Instance.Format("Transfer_ProgramsPartly", 1), Notes(all, 2, 0, true).Last());
    }

    // ---- passing the PC on ----

    /// <summary>The list only leads somewhere: the export, two pages, Windows' own reset page and the account's devices.</summary>
    [Fact]
    public void PassingThePcOnDeletesNothing()
    {
        var steps = Vm.PassOnSteps;
        Assert.Equal([1, 2, 3, 4, null], steps.Select(s => s.Number));
        Assert.Null(steps[^1].Action);
        steps[2].Action!.Execute(null);
        steps[3].Action!.Execute(steps[3].Parameter);
        Assert.Equal(["ms-settings:recovery", "https://account.microsoft.com/devices"], _window.Links);
        steps[1].Action!.Execute(steps[1].Parameter);
        Assert.Equal(Page.Storage, Vm.CurrentPage);
        Assert.Empty(_window.App.Pc.Processes.Calls);
        Assert.Empty(_window.App.Services.Store.All());
    }
}
