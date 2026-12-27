using System.Globalization;
using System.Resources;
using Optimizer.App.Services;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// What the dialogs say: the restore point question after no restore point came of it, the confirmation with nothing to
/// apply, and the names of the icon-only title bar buttons. No window is opened and nothing on the system is read (the
/// runner's apply runs on the fakes of <see cref="AppFixture"/>, so it takes the change gate).
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class DialogTextTests
{
    private static readonly ResourceManager Strings = new("Optimizer.App.Resources.Strings", typeof(Loc).Assembly);

    /// <summary>
    /// The engine asks when System Protection is off and when it is on but Windows refused to create a restore point:
    /// the question is told which, so it does not claim protection is off and offer to turn it on.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, false)]
    public void TheRestorePointQuestionKnowsWhetherProtectionIsOn(bool? enabled, bool told)
    {
        var dialogs = new FakeDialogs();
        var protection = new ChangeRunner.Protection(new FakeRestorePoints { Enabled = enabled });
        protection.Read();
        Assert.Equal(RestorePointChoice.Cancel, protection.Ask(dialogs));
        Assert.Equal([told], dialogs.RestorePointQuestions);
    }

    [Fact]
    public void AFailedProtectionReadAsksAsIfItWereOff()
    {
        var dialogs = new FakeDialogs();
        var protection = new ChangeRunner.Protection(new ThrowingRestorePoints());
        protection.Read();
        protection.Ask(dialogs);
        Assert.Equal([false], dialogs.RestorePointQuestions);
    }

    /// <summary>
    /// The question itself reads nothing: System Protection is read on the engine's thread as the restore point starts,
    /// since that WMI query on the window's thread held the window before the question (for seconds when WMI is the trouble).
    /// </summary>
    [Fact]
    public void TheQuestionAsksWmiNothingOnTheWindowsThread()
    {
        var dialogs = new FakeDialogs();
        var points = new FakeRestorePoints { Enabled = true };
        var protection = new ChangeRunner.Protection(points);
        // Nothing was read yet, so the question does not know that protection is on; after Read it keeps what that found.
        protection.Ask(dialogs);
        protection.Read();
        points.Enabled = false;
        protection.Ask(dialogs);
        Assert.Equal([false, true], dialogs.RestorePointQuestions);
    }

    /// <summary>
    /// The question's buttons come in Tab order as on screen, the primary one first and Cancel last, while the callers
    /// list them the other way round: Tab went from Cancel on the right to the left. The window is built, not shown.
    /// </summary>
    [Fact]
    public void TheQuestionsButtonsComeInTabOrderAsOnScreen()
    {
        string[]? labels = null;
        int[]? columns = null;
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var window = new MessageWindow("Title", "Text", "Cancel", "Continue", "Turn on");
                var buttons = window.Buttons.Children.OfType<Wpf.Ui.Controls.Button>().ToList();
                labels = buttons.Select(b => b.Content as string ?? "").ToArray();
                columns = buttons.Select(System.Windows.Controls.Grid.GetColumn).ToArray();
                window.Close();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
        Assert.NotNull(labels);
        Assert.NotNull(columns);
        Assert.Equal(["Turn on", "Continue", "Cancel"], labels);
        Assert.Equal([0, 1, 2], columns);
    }

    /// <summary>
    /// A button has the focus when the question opens: the primary one where the answer only goes on, Cancel where the
    /// primary removes or risks something (Expert mode, uninstall, the generic question unless told otherwise), so Enter
    /// never takes that by accident. The windows are built, not shown.
    /// </summary>
    [Fact]
    public void TheQuestionFocusesTheSafeChoiceWhereSomethingGoes()
    {
        var cancel = Loc.Instance["Confirm_Cancel"];
        var focused = new List<string>();
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                foreach (var window in new[]
                         {
                             new MessageWindow("Title", "Text", "Cancel", "Continue", "Turn on"),
                             new MessageWindow("Title", "Text", "Cancel", "Remove").WithSafeFocus(),
                             Dialogs.ExpertDialog(),
                             Dialogs.UninstallDialog(new(0), @"C:\Data", pawnIoInstalled: false),
                             Dialogs.UninstallDialog(new(3), @"C:\Data", pawnIoInstalled: true),
                             Dialogs.RestorePointDialog(protectionOn: false),
                         })
                {
                    focused.Add(window.FocusedButton?.Content as string ?? "");
                    window.Close();
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
        Assert.Equal(["Turn on", "Cancel", cancel, cancel, cancel, Loc.Instance["Rp_Enable"]], focused);
    }

    /// <summary>
    /// The uninstall question names every backup that goes with the data folder: only this account's readable ones counted,
    /// and the originals of another account or in a damaged file went without a word.
    /// </summary>
    [Fact]
    public void TheUninstallQuestionNamesEveryKindOfBackup()
    {
        Assert.Null(Dialogs.UninstallWarning(new(0)));
        Assert.Equal((Loc.Instance.Format("Uninstall_WarningTitle", 3), Loc.Instance["Uninstall_Warning"]), Dialogs.UninstallWarning(new(3)));
        BackupCounts others = new(0, 11)
        {
            Accounts = [new("S-1-5-21-1-1-1-1002", @"PC\Anna", 9), new("S-1-5-21-1-1-1-1003", null, 2)],
        };
        var names = $"Anna (9), {Loc.Instance["Uninstall_UnknownAccount"]} (2)";
        Assert.Equal((Loc.Instance["Uninstall_WarningBackups"], Loc.Instance.Format("Uninstall_WarningOthers", 11, names)), Dialogs.UninstallWarning(others));
        // A file of a tweak this version knows by its title, another one by its name.
        var both = others with { Own = 3, Unreadable = 2, UnreadableFiles = [new(@"C:\b\power.fastStartupOff.json.damaged", ""), new(@"C:\b\service.change_x-1a2b3c4d.json", "")] };
        var title = ChangeRunner.TitleOf(Optimizer.Core.Tweaks.TweakCatalog.Current.Get("power.fastStartupOff")!, Loc.Instance.Language);
        Assert.Equal((Loc.Instance.Format("Uninstall_WarningTitle", 3),
                string.Join("\n", Loc.Instance["Uninstall_Warning"], Loc.Instance.Format("Uninstall_WarningOthers", 11, names),
                    Loc.Instance.Format("Uninstall_WarningUnreadable", 2, title + ", service.change_x-1a2b3c4d.json"))),
            Dialogs.UninstallWarning(both));
    }

    /// <summary>
    /// The uninstall details start with the data folder, which is deleted: as the last line under "Stays on the PC" it read
    /// as one more thing that stays. They name the PawnIO driver only when it is on the PC.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheUninstallDetailsNamePawnIoOnlyWhenItIsInstalled(bool installed)
    {
        var details = Dialogs.UninstallDetails(@"C:\Data", installed);
        Assert.Equal(installed, details.Contains(Loc.Instance["Uninstall_DetailsPawnIo"], StringComparison.Ordinal));
        Assert.Equal(installed, details.Contains("PawnIO", StringComparison.Ordinal));
        Assert.StartsWith(Loc.Instance.Format("Uninstall_DataFolder", @"C:\Data") + "\n" + Loc.Instance["Uninstall_Details"], details, StringComparison.Ordinal);
    }

    /// <summary>
    /// A question with a long list (every folder of a cleanup) on a short screen: the text scrolls and the buttons stay in
    /// view. It had no limit, so they went below the screen. The window is built and laid out, not shown.
    /// </summary>
    [Fact]
    public void ALongQuestionScrollsAndKeepsItsButtons()
    {
        double buttonsEnd = 0, scrolls = 0, shortScrolls = 0;
        bool stop = false, shortStop = true;
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                (double End, double Scrolls, bool Stop) Lay(string text)
                {
                    var window = new MessageWindow("Title", text, "Cancel", "Clean");
                    var root = window.Root;
                    // What the window gives its content at 672 px of room
                    root.Measure(new System.Windows.Size(560, 624));
                    root.Arrange(new System.Windows.Rect(0, 0, 560, Math.Min(624, root.DesiredSize.Height)));
                    root.UpdateLayout();
                    var end = window.Buttons.TranslatePoint(new System.Windows.Point(0, window.Buttons.ActualHeight), root).Y;
                    var result = (end, window.ContentScroll.ScrollableHeight, window.ContentScroll.Focusable);
                    window.Close();
                    return result;
                }
                (buttonsEnd, scrolls, stop) = Lay(string.Join("\n", Enumerable.Range(1, 60).Select(i => $@"C:\Folder {i}")));
                (_, shortScrolls, shortStop) = Lay("One line.");
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
        Assert.InRange(buttonsEnd, 1, 624);
        Assert.True(scrolls > 0);
        Assert.True(stop, "the text is a Tab stop while it scrolls");
        Assert.Equal(0, shortScrolls);
        Assert.False(shortStop);
    }

    /// <summary>
    /// What a change can be noticed in was only said after it was made (the Changes page), and a batch hid that one of its
    /// changes has a moderate risk: the confirmation says both, on the row of the change.
    /// </summary>
    [Fact]
    public async Task TheConfirmationSaysWhereAChangeIsNoticedAndWhichOneHasARisk()
    {
        using var app = new AppFixture();
        var lang = Loc.Instance.Language;
        var labels = Optimizer.Core.Docs.Labels.Current;
        var batch = TweakCatalog.Current.Tweaks.Where(t => !t.Hidden && t.IsBatchSafe).ToList();
        Assert.Contains(batch, t => t.EffectiveRisk == Risk.Moderate && t.CanAffect.Count > 0);
        Assert.Contains(batch, t => t.EffectiveRisk == Risk.Safe);
        // None of them loses its tick in "Apply recommended", also not one that writes a power setting with a caution.
        Assert.DoesNotContain(batch, ChangeRunner.AsksAlone);

        var items = (await app.Runner.BatchRequestAsync(batch, "Title", "")).Items;
        foreach (var (t, item) in batch.Zip(items))
        {
            Assert.Equal(t.EffectiveRisk == Risk.Safe ? null : labels.Get(lang, "badge.riskModerate"), item.Risk?.Text);
            Assert.NotEqual(false, item.Risk?.Caution);
            foreach (var s in t.CanAffect) Assert.Contains(labels.Get(lang, $"symptom.{s}"), item.Notice, StringComparison.Ordinal);
            Assert.Equal(t.CanAffect.Count == 0, item.Notice is null);
            // One change on its own has the same line.
            var status = new TweakStatus(t, TweakState.NotApplied, 0, [], null, false, [], false);
            Assert.Equal(item.Notice, ChangeRunner.ConfirmRequestFor(t, status, true, "Title", "", []).Notice);
        }
    }

    /// <summary>
    /// The confirmation shows a change's tags as its row does: a moderate risk as "Moderate risk" in the caution color, not
    /// as a gray "Moderate". What the row leaves out as the usual case is said here: safe, reversible.
    /// </summary>
    [Fact]
    public void TheConfirmationShowsTheRowsTags()
    {
        foreach (var t in TweakCatalog.Current.Tweaks.Where(t => !t.Hidden))
        {
            var status = new TweakStatus(t, TweakState.NotApplied, 0, [], null, false, [], false);
            var badges = ChangeRunner.ConfirmRequestFor(t, status, true, "Title", "", []).Badges;
            var row = new Optimizer.App.ViewModels.TweakItemViewModel(status, Loc.Instance.Language, null!, null).Badges;
            Assert.Equal(row, badges.Where(row.Contains));
            Assert.Equal(t.EffectiveRisk != Risk.Safe || t.Reversibility != Reversibility.Reversible || t.IsBootCritical || t.AntiCheatSensitive, badges.Any(b => b.Caution));
            var usual = badges.Except(row).Select(b => b.Text).ToList();
            var labels = Optimizer.Core.Docs.Labels.Current;
            List<string> expected = [];
            if (t.EffectiveRisk == Risk.Safe) expected.Add(labels.Get(Loc.Instance.Language, "risk.Safe"));
            if (t.Reversibility == Reversibility.Reversible) expected.Add(labels.Get(Loc.Instance.Language, "reversibility.Reversible"));
            Assert.Equal(expected, usual);
        }
    }

    /// <summary>Through the runner, one change and a batch: the question gets what was read as the restore point started.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AnApplyAsksWithWhatTheRestorePointStepRead(bool enabled, bool batch)
    {
        using var fx = new AppFixture();
        fx.Pc.RestorePoints.Enabled = enabled;
        fx.Pc.RestorePoints.CreateFails = true;
        var tweak = TweakCatalog.Current.Get("explorer.fileExtensions")!;
        if (batch) Assert.Empty(await fx.Runner.ApplyBatchAsync([tweak], "Title", "Summary"));
        else Assert.False(await fx.Runner.ApplyAsync(tweak));
        Assert.Equal([enabled], fx.Dialogs.RestorePointQuestions);
    }

    /// <summary>
    /// A batch result names what failed and says nothing of counts that are zero ("0 failed, 0 skipped" was noise, and
    /// "skipped" was never explained).
    /// </summary>
    [Fact]
    public void TheBatchResultNamesFailuresAndLeavesOutZeros()
    {
        using var fx = new AppFixture();
        var ok = TweakCatalog.Current.Get("explorer.fileExtensions")!;
        var bad = TweakCatalog.Current.Get("privacy.advertisingIdOff")!;
        BatchItemResult R(TweakDefinition t, ApplyOutcome o) => new(t, new ApplyResult(o, []));

        Assert.Equal(Loc.Instance.Format("Result_BatchApplied", 1), fx.Runner.BatchText(new BatchOutcome([R(ok, ApplyOutcome.Applied)])));
        var mixed = fx.Runner.BatchText(new BatchOutcome([R(ok, ApplyOutcome.Applied), R(bad, ApplyOutcome.Failed), R(ok, ApplyOutcome.Blocked)]));
        Assert.Equal(string.Join(" ", Loc.Instance.Format("Result_BatchApplied", 1), Loc.Instance.Format("Result_BatchNotNeeded", 1),
            Loc.Instance.Format("Result_BatchFailedNames", fx.Runner.Title(bad))), mixed);
    }

    /// <summary>Undo all names what it could not undo and why: "Not fully undone: 1" named neither.</summary>
    [Fact]
    public void UndoAllNamesWhatStaysAndWhy()
    {
        using var fx = new AppFixture();
        var ok = TweakCatalog.Current.Get("explorer.fileExtensions")!;
        var bad = TweakCatalog.Current.Get("privacy.advertisingIdOff")!;
        var outcome = new UndoAllOutcome([(ok, new RevertResult(true, [], [])), (bad, new RevertResult(false, [], [new("Access denied.")]))]);
        Assert.Equal(Loc.Instance.Format("Result_UndoAllIncomplete", 1, $"{fx.Runner.Title(bad)} (Access denied)"), ChangeRunner.UndoAllIncompleteText(outcome));
    }

    /// <summary>A Changes row's line leads with the state: "Values: 9 On" read as nine values that are on.</summary>
    [Fact]
    public void AChangesRowLeadsWithItsState()
    {
        var row = new Optimizer.App.ViewModels.ChangeRecordItem("x", "Title", "16.12.2026 20:14", "9 values", "On", "Ok", true);
        Assert.Equal("On, 16.12.2026 20:14, 9 values", row.MetaText);
        Assert.Equal("16.12.2026 20:14, 9 values", (row with { StateText = "" }).MetaText);
    }

    /// <summary>The impact filter counts per level and leaves out levels no tweak reaches, but never the chosen one.</summary>
    [Fact]
    public void TheImpactFilterOffersOnlyLevelsWithTweaks()
    {
        var options = Optimizer.App.ViewModels.MainViewModel.ImpactOptions([0, 1, 1, 2], chosen: 4);
        Assert.Equal([0, 1, 2, 4], options.Select(o => o.Min));
        Assert.EndsWith("(3)", options[1].Text);
        Assert.EndsWith("(0)", options[3].Text);
        Assert.Equal([0, 1, 2, 3, 4, 5], Optimizer.App.ViewModels.MainViewModel.ImpactOptions(null, 0).Select(o => o.Min));
    }

    private sealed class ThrowingRestorePoints : Optimizer.Core.Backup.IRestorePoints
    {
        public bool? IsEnabled() => throw new InvalidOperationException("WMI is not available");
        public void Enable(int maxPercent = 5) => throw new NotSupportedException();
        public Task<bool> CreateAsync(string description) => throw new NotSupportedException();
    }

    /// <summary>A registry value is a path in every row of the table, also where only bits, one part or the whole key change.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("target.registryBits", false)]
    [InlineData("target.registryToken", false)]
    [InlineData("target.registryKey", false)]
    [InlineData("target.service", true)]
    [InlineData("target.powerMode", true)]
    public void RegistryPathsKeepTheFontOfPaths(string? key, bool words) =>
        Assert.Equal(words, ConfirmWindow.InWords(new ChangeLine("HKCU\\Key\\Value", "0", "1", new TargetText { Key = key, Args = ["x"] })));

    /// <summary>
    /// The values of an undo are those Tunero wrote and those it kept. Somebody may have changed one since, and Undo then
    /// leaves it alone, so the first column does not say that it is so now.
    /// </summary>
    [Theory]
    [InlineData(false, false, "Confirm_Now", "Confirm_New")]
    [InlineData(true, false, "Confirm_SetByTunero", "Confirm_Restore")]
    [InlineData(true, true, "Confirm_SetByTunero", "Confirm_Original")]
    public void AnUndoSaysWhatTuneroSet(bool isUndo, bool viewOnly, string before, string after) =>
        Assert.Equal((before, after), ConfirmWindow.ColumnKeys(new ConfirmRequest("Title", "", [], [], [], null, isUndo) { ViewOnly = viewOnly }));

    /// <summary>Every value already set: the blue bar alone says it, without red reasons it cannot be applied or warnings.</summary>
    [Fact]
    public void AConfirmationWithNothingToApplyShowsNoBlocksOrWarnings()
    {
        var same = new ConfirmRequest("Title", "", [new ChangeLine("HKCU\\Key\\Value", "1", "1")], [], ["A warning"], "Anti-cheat", false)
        {
            Blocks = ["Needs administrator rights"],
        };
        Assert.True(ConfirmWindow.NothingToApply(same));
        var (blocks, warnings) = ConfirmWindow.Notes(same, nothingToDo: true);
        Assert.Empty(blocks);
        Assert.Empty(warnings);

        // A real change keeps both, the anti-cheat warning last.
        var change = same with { Changes = [new ChangeLine("HKCU\\Key\\Value", "0", "1")] };
        Assert.False(ConfirmWindow.NothingToApply(change));
        (blocks, warnings) = ConfirmWindow.Notes(change, nothingToDo: false);
        Assert.Equal(["Needs administrator rights"], blocks);
        Assert.Equal(["A warning", "Anti-cheat"], warnings);

        // An undo and a value that cannot be read always count as something to do.
        Assert.False(ConfirmWindow.NothingToApply(same with { IsUndo = true }));
        Assert.False(ConfirmWindow.NothingToApply(same with { Changes = [new ChangeLine("HKCU\\Key\\Value", "?", "?")] }));
    }

    [Theory]
    [InlineData("TitleBarCloseButton", "", "Common_Close")]
    [InlineData("TitleBarMaximizeButton", "", "Window_Maximize")]
    [InlineData("TitleBarMinimizeButton", "", "Window_Minimize")]
    [InlineData("", "PART_ToggleButton", "Nav_Toggle")]
    [InlineData("CloseButton", "", "Common_Close")]
    [InlineData("OkButton", "", null)]
    public void TitleBarButtonsGetANameInBothLanguages(string name, string automationId, string? key)
    {
        Assert.Equal(key, IconButtonNames.KeyFor(name, automationId));
        if (key is null) return;
        var en = Strings.GetString(key, CultureInfo.GetCultureInfo("en"));
        var de = Strings.GetString(key, CultureInfo.GetCultureInfo("de"));
        Assert.False(string.IsNullOrWhiteSpace(en), key);
        Assert.False(string.IsNullOrWhiteSpace(de), key);
    }
}
