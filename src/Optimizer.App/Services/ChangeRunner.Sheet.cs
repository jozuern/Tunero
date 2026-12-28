using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Setups;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;
using Badge = Optimizer.App.ViewModels.Badge;

namespace Optimizer.App.Services;

/// <summary>What came of the ticked rows of a sheet.</summary>
/// <param name="LeftOut">The changes whose tick the user took away.</param>
internal sealed record TickedRun(IReadOnlyList<BatchItemResult> Results, IReadOnlyList<TweakDefinition> LeftOut)
{
    public static readonly TickedRun None = new([], []);

    /// <summary>Something was tried, and Stop left nothing out: every change of the list is decided.</summary>
    public bool Decided { get; init; }
}

public sealed partial class ChangeRunner
{
    /// <summary>The sheet of one change, once its question was answered with yes.</summary>
    private sealed class Slot
    {
        public ChangeSheet? Sheet { get; set; }
    }

    /// <summary>
    /// <see cref="ExclusiveAsync"/> for a change with a sheet: from the question to its end it is the only one, and the window
    /// stays open with the result. Whoever waits for this method goes on when it is closed, so that two sheets never lie on
    /// top of each other; the next change of another part of the app does not have to wait for somebody to read.
    /// </summary>
    private async Task<T> InSheetAsync<T>(string what, Func<Slot, Task<T>> work, T whenNotRun)
    {
        var slot = new Slot();
        var result = await ExclusiveAsync(what, async () =>
        {
            try
            {
                return await work(slot);
            }
            catch (Exception ex) when (slot.Sheet is { IsDone: false })
            {
                slot.Sheet.Fail(ex.Message);
                // Part of it may be changed: the pages read the PC again.
                Changed?.Invoke(this, null);
                throw;
            }
        }, whenNotRun);
        if (slot.Sheet is not { } sheet) return result;
        sheet.Finish();
        await sheet.Closed;
        return result;
    }

    /// <summary>Asks; with yes the sheet stays open for what follows.</summary>
    private async Task<ConfirmResult?> AskAsync(ConfirmRequest request, Slot slot)
    {
        if (request.Sheet is { } sheet) sheet.Undo = rows => TakeBackAsync(sheet, rows);
        var answer = await dialogs.AskInSheetAsync(request);
        if (answer is not null) _answered = slot.Sheet = request.Sheet;
        return answer;
    }

    private ChangeSheet? _answered;

    /// <summary>Ends when no sheet with a result is open (any more): what is said next would cut into it.</summary>
    internal Task SheetRead => _answered?.Closed ?? Task.CompletedTask;

    /// <summary>
    /// Undo from the result, of one row or all of them. Not in the line of the changes that wait for a scan: whoever made
    /// the change may hold that line until the sheet is closed.
    /// </summary>
    private async Task TakeBackAsync(ChangeSheet sheet, IReadOnlyList<SheetRow> rows)
    {
        var ran = false;
        var undone = await RunAloneAsync("undo from the result", async () =>
        {
            ran = true;
            using var work = Work.Begin(Loc.Instance[rows.Count == 1 ? "Work_UndoOne" : "Work_UndoPicked"], duration: Durations.For(rows.Select(r => r.Tweak)));
            try
            {
                Took(sheet, await Session.UndoSetAsync(rows.Select(r => r.Tweak).ToList(), StepsOf(work, sheet)));
            }
            finally
            {
                Changed?.Invoke(this, rows.Count == 1 ? rows[0].Tweak : null);
            }
            return true;
        }, false);
        if (!undone) sheet.Message = Loc.Instance[ran ? "Sheet_RowUndoFailed" : "Change_Busy"];
    }

    /// <summary>The results of an undo, in the rows and in the result line.</summary>
    private void Took(ChangeSheet sheet, UndoAllOutcome outcome)
    {
        foreach (var (t, result) in outcome.Results) sheet.RowOf(t)?.Ended(result);
        NoteSignOut(outcome.Results);
        // Under "engine", like its own line per failed action: the Changes page lists every "change" line, and this one
        // has no data to show there in the UI language (the result names the failures).
        foreach (var (t, result) in outcome.Results.Where(r => !r.Result.Success))
            Log.Warn("engine", $"undo of {t.Id} incomplete: {string.Join("; ", result.Errors)}");
        if (outcome is { Failed: 0, Results: [var (tweak, only)] }) Report(UndoneText(ShownTitle(tweak), only), only.AlreadyRevertedByWindows.Count > 0 ? InfoBarSeverity.Informational : InfoBarSeverity.Success, sheet);
        else Report(UndoneText(outcome), outcome.Failed == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Error, sheet);
    }

    /// <summary>The result line of several undone changes.</summary>
    internal static string UndoneText(UndoAllOutcome outcome)
    {
        var text = outcome.Failed == 0 ? Loc.Instance.Format("Result_UndoAll", outcome.Undone) : UndoAllIncompleteText(outcome);
        var left = outcome.Results.Where(r => r.Result.Kept).Select(r => TitleOf(r.Tweak, Loc.Instance.Language)).ToList();
        if (left.Count > 0) text = $"{text} {Loc.Instance.Format("Result_UndoAllLeft", string.Join("; ", left))}";
        return ToFinish(text, outcome.Restart, outcome.SignOut);
    }

    /// <summary>The steps of a run, for the bar at the bottom of the window and for the rows of the sheet.</summary>
    private Progress<BatchStep> StepsOf(WorkProgress.Scope work, ChangeSheet? sheet) => new(s =>
    {
        sheet?.Step(s);
        if (s.RestorePoint) work.Indeterminate(Loc.Instance["Work_RestorePoint"]);
        else
        {
            work.Duration = s.Tweak is { } slow ? Durations.For(slow) : null;
            work.Step(s.Done, s.Total, s.Tweak is { } t ? ShownTitle(t) : null);
        }
    });

    // ---------------- what a sheet shows ----------------

    /// <summary>The tags of a row: all of them in the full view; in the simple one what waits for a restart or takes minutes, and the first risk.</summary>
    private List<Badge> TagsOf(TweakDefinition t, long? number = null)
    {
        var lang = Loc.Instance.Language;
        var tags = TweakItemViewModel.BadgesFor(t, Labels.Current, lang);
        if (!FullView())
        {
            var said = new[] { "badge.restart", "badge.signOut", "badge.takesMinutes" }.Select(k => Labels.Current.Get(lang, k)).ToHashSet(StringComparer.Ordinal);
            var risk = tags.Find(b => b.Caution);
            tags = [.. tags.Where(b => b == risk || said.Contains(b.Text))];
        }
        if (number is { } n && t.Value is { } value) tags.Insert(0, new Badge(value.Text(lang, n), false));
        return tags;
    }

    /// <summary>What people will notice, in everyday words, else what the page says can stop working.</summary>
    private static string? WillNotice(TweakDefinition t) => PlainTexts.Of(t.Id, Loc.Instance.Language)?.Notice ?? ChangeRecordItem.NoticeOf(t.CanAffect);

    private static string? LooksText(IEnumerable<TweakDefinition> tweaks) => LookChange.Of(tweaks) is not { Count: > 0 } areas ? null
        : Loc.Instance.Format("Sheet_Looks", string.Join(", ", areas.Select(a => Loc.Instance[$"Sheet_Look{a}"])));

    /// <summary>The tweak writing the number the caller asks for, for its values; the engine checks the number again.</summary>
    private static TweakDefinition Numbered(TweakDefinition t, ApplyOptions options) =>
        options.Values.TryGetValue(t.Id, out var n) && t.Value?.Accepts(n) == true ? t.WithValue(n) : t;

    /// <summary>The number to show with the change: the one asked for here, or the one an import or a setup brings; null for the recommended one.</summary>
    private static long? NumberOf(TweakDefinition t, ApplyOptions options) =>
        options.Values.TryGetValue(t.Id, out var n) ? n : t.WrittenValue is { } own && own != t.RecommendedValue ? own : null;

    /// <summary>
    /// A change people have to say yes to by itself: its row carries its warnings as a question and starts without a tick, and
    /// it is applied after the others. The one place that decides it, for the rows and for the run. Also a power plan setting
    /// whose value brings what people do not expect (no password after sleep); a tweak of the catalog that writes such a value
    /// says it in its own words and goes with the others.
    /// </summary>
    internal static bool AsksAlone(TweakDefinition t) => AsksAlone(t, new ApplyOptions());

    /// <summary>The same for rows the user ticked by hand, of which more go together (<see cref="ApplyOptions.ChosenByHand"/>).</summary>
    private static bool AsksAlone(TweakDefinition t, ApplyOptions with) =>
        !with.TakesTogether(t) || (Optimizer.Core.Power.PowerSettings.IsOwn(t.Id) && Optimizer.Core.Power.PowerSettings.CautionsOf(t).Count > 0);

    /// <summary>A change to make, as a row. One that always asks on its own gets its warnings as that question and no tick.</summary>
    /// <param name="note">What is good to know before it is ticked and no reason to leave the tick out.</param>
    private SheetRow RowFor(TweakDefinition t, ApplyOptions options, string? group = null, string? note = null)
    {
        var values = services.Engine.Preview(Numbered(t, options));
        var number = NumberOf(t, options);
        if (!AsksAlone(t, options)) return new SheetRow(t, ShownTitle(t)) { Notice = WillNotice(t), Tags = TagsOf(t, number), Values = values, Group = group, Note = note };
        var request = ConfirmRequestFor(t, services.Engine.Detect(t, facts()), expertMode(), "", "", [], plain: !FullView());
        var asks = request.AntiCheatWarning is { } antiCheat ? [.. request.Warnings, antiCheat] : request.Warnings;
        return new SheetRow(t, ShownTitle(t))
        {
            Notice = WillNotice(t), Tags = TagsOf(t, number), Values = values, Group = group, Note = note,
            Blocked = request.Blocks.Count > 0 ? string.Join(" ", request.Blocks) : null,
            Asks = asks.Count > 0 ? string.Join(" ", asks)
                : Loc.Instance[t.AntiCheatSensitive ? "Badge_TipAntiCheat" : t.Reversibility == Reversibility.Reinstall ? "Badge_TipReinstall" : "Badge_TipExpert"],
        };
    }

    /// <summary>A change to undo, as a row: when it was made instead of what its words promise, which is what goes away.</summary>
    private SheetRow UndoRowFor(TweakDefinition t, TweakBackup backup, string? group = null) => new(t, ShownTitle(t), takesBack: true)
    {
        Notice = Loc.Instance.Format("Sheet_UndoNotice", DateText.DateAndClock(backup.LastApplied.LocalDateTime)),
        Tags = UndoBadges([t]), Values = services.Engine.Saved(backup), Group = group,
    };

    /// <summary>The lines of several changes, each with the title of its change on top.</summary>
    private static List<ChangeLine> LinesOf(IEnumerable<SheetRow> rows) =>
        [.. rows.SelectMany(r => r.Values.Select(v => v with { Target = $"{r.Title}\n{v.Target}" }))];

    // ---------------- apply ----------------

    /// <summary>Confirms and applies one tweak. Returns true when something was written and is still there when the sheet is closed.</summary>
    public Task<bool> ApplyAsync(TweakDefinition t) => ApplyAsync(t, new ApplyOptions());

    /// <param name="with">The user's own number (<see cref="ApplyOptions.Values"/>) and the setup that asks; what the user confirms here is added.</param>
    public async Task<bool> ApplyAsync(TweakDefinition t, ApplyOptions with)
    {
        ChangeSheet? sheet = null;
        var written = await InSheetAsync($"apply {t.Id}", async slot =>
        {
            if (await RefusedBySearchAsync()) return false;
            ChangeLogText.Remember(t);
            var currentFacts = facts();
            var request = await RequestAsync(t, with, currentFacts);
            var confirm = await AskAsync(request, slot);
            if (confirm is null) return false;
            sheet = request.Sheet!;

            using var work = Work.Begin(Loc.Instance["Work_ApplyOne"], duration: Durations.For(t), inSheet: () => sheet.IsShown);
            work.Indeterminate(request.Title);
            sheet.Begin(Loc.Instance["Work_ApplyOne"]);
            sheet.Step(new BatchStep(0, 1, t));
            var protection = new Protection(services.RestorePoints);
            var note = RestorePointNote(work);
            IProgress<BatchStep> onSheet = new Progress<BatchStep>(sheet.Step);
            var options = with with
            {
                ExpertMode = expertMode(),
                AcknowledgeAntiCheat = confirm.AcknowledgedAntiCheat,
                RestorePointStarting = () =>
                {
                    note();
                    onSheet.Report(new BatchStep(0, 1, t, RestorePoint: true));
                    protection.Read();
                },
            };
            if (await Session.ApplyAsync(t, currentFacts, options, () => protection.Ask(dialogs)) is not { } result)
            {
                sheet.Close();
                return false;
            }
            var restorePointFailed = result.Outcome == ApplyOutcome.NeedsRestorePointDecision;
            if (!restorePointFailed) sheet.RowOf(t)?.Ended(result);
            Applied?.Invoke(this, new AppliedChanges([new BatchItemResult(t, result)]) { BackupsNotUpdated = result.BackupNotUpdated });
            Report(ResultText(t, request.Title, result), SeverityOf(result), sheet);
            var done = result.Outcome is ApplyOutcome.Applied or ApplyOutcome.AppliedIneffective;
            if (done && t is { SignOut: true, Restart: false }) NoteSignOut(t, on: true);
            sheet.Finish(restorePointFailed ? Loc.Instance["Result_NoRestorePoint"] : null);
            // A failed apply can leave a backup behind (a rollback that did not work): the pages show it as a change.
            if (done || result.Outcome == ApplyOutcome.Failed) Changed?.Invoke(this, t);
            return done;
        }, false);
        return written && sheet?.Rows[0].Mark != RowMark.Undone;
    }

    /// <summary>The question about one change with its sheet (also used by the --confirm-shot developer switch).</summary>
    internal async Task<ConfirmRequest> RequestAsync(TweakDefinition t, ApplyOptions with, Facts currentFacts)
    {
        var (status, row) = await Task.Run(() =>
        {
            var numbered = Numbered(t, with);
            return (services.Engine.Detect(t, currentFacts), new SheetRow(t, ShownTitle(t)) { Notice = WillNotice(t), Tags = TagsOf(t, NumberOf(t, with)), Values = services.Engine.Preview(numbered) });
        });
        // The simple view says what people notice; what the page's summary explains is one click away in the details.
        var plain = FullView() ? null : PlainTexts.Of(t.Id, Loc.Instance.Language)?.Notice;
        var request = ConfirmRequestFor(t, status, expertMode(), row.Title, plain ?? Summary(t), row.Values, plain: !FullView());
        if (plain is not null) request = request with { Badges = row.Tags };
        else if (NumberOf(t, with) is not null && row.Tags is [var number, ..]) request = request with { Badges = [number, .. request.Badges] };
        // A service turned off takes the ones that need it along: named where it is decided, from what runs right now.
        if (t is { DocId: "service.change", Actions: [ServiceAction service] })
            request = request with { Warnings = [.. request.Warnings, .. await Task.Run(() => Optimizer.Core.Services.ServiceManager.Warnings(service, services.Context.Services, Loc.Instance.Language))] };
        return request with
        {
            Note = RestorePointNote(),
            Notice = plain is null ? request.Notice : null,
            Sheet = NewSheet([row], isBatch: false, looks: [t]),
        };
    }

    private ChangeSheet NewSheet(IReadOnlyList<SheetRow> rows, bool isBatch, bool undoes = false, IEnumerable<TweakDefinition>? looks = null, string? setup = null, string? gone = null, bool improves = false) =>
        new(rows, isBatch, undoes)
        {
            ShowsValues = FullView(), Restart = RestartWindows, SignOut = SignOut, Setup = setup, Gone = gone,
            Looks = LooksText(looks ?? rows.Select(r => r.Tweak)),
            // "Improved" is said of what Tunero recommends, not of what somebody ticked, a value set back or a service.
            Improves = improves,
        };

    /// <summary>The confirmation of a batch: its changes with their ticks and every value (also used by the --confirm-shot developer switch).</summary>
    internal Task<ConfirmRequest> BatchRequestAsync(IReadOnlyList<TweakDefinition> tweaks, string title, string summary) =>
        BatchRequestAsync(tweaks, title, summary, new ApplyOptions());

    private async Task<ConfirmRequest> BatchRequestAsync(IReadOnlyList<TweakDefinition> tweaks, string title, string summary, ApplyOptions with, bool improves = false)
    {
        var lang = Loc.Instance.Language;
        var asks = tweaks.Any(t => AsksAlone(t, with));
        // What asks on its own stands at the end, under a heading that says why it has no tick.
        // A service turned off takes the ones that need it along, as the question about a single one says (RequestAsync).
        var needed = Optimizer.Core.Services.ServiceManager.DependenciesNow(services.Context.Services);
        string? NoteOf(TweakDefinition t) => t is { DocId: "service.change", Actions: [ServiceAction service] }
            && Optimizer.Core.Services.ServiceManager.Warnings(service, needed, lang) is { Count: > 0 } warnings ? string.Join(" ", warnings) : null;
        var rows = await Task.Run(() => tweaks.OrderBy(t => AsksAlone(t, with) ? 1 : 0)
            .Select(t => RowFor(t, with, !asks ? null : Loc.Instance[AsksAlone(t, with) ? "Sheet_OnlyTicked" : "Sheet_Together"], NoteOf(t))).ToList());
        // How many stands above the ticks and on the button.
        var badges = new List<Badge>();
        if (tweaks.Any(t => t.Restart)) badges.Add(new(Labels.Current.Get(lang, "badge.restart"), false));
        if (tweaks.Any(t => t is { SignOut: true, Restart: false })) badges.Add(new(Labels.Current.Get(lang, "badge.signOut"), false));
        var duration = Durations.For(tweaks);
        if (duration is not null) badges.Add(new(Labels.Current.Get(lang, "badge.takesMinutes"), false));
        // The risk is the only caution tag a change of a batch can have (IsBatchSafe).
        var items = rows.Select(r => new ConfirmItem(r.Title, TweakItemViewModel.BadgesFor(r.Tweak, Labels.Current, lang).Find(b => b.Caution), ChangeRecordItem.NoticeOf(r.Tweak.CanAffect))).ToList();
        return new ConfirmRequest(title, summary, LinesOf(rows), badges, [], null, false)
        {
            Duration = duration, Note = RestorePointNote(), Items = items, Sheet = NewSheet(rows, isBatch: true, improves: improves),
            // Not every change of such a list can be taken back whole, and its own line says so.
            Footer = asks || FullView() ? null : Loc.Instance["Sheet_CanUndo"],
        };
    }

    /// <summary>Applies the ticked ones of the given set after one confirmation that lists every change.</summary>
    public Task<IReadOnlyList<BatchItemResult>> ApplyBatchAsync(IReadOnlyList<TweakDefinition> tweaks, string title, string summary) =>
        ApplyBatchAsync(tweaks, title, summary, new ApplyOptions());

    /// <inheritdoc cref="ApplyBatchAsync(IReadOnlyList{TweakDefinition}, string, string)"/>
    /// <param name="with">The user's own numbers (<see cref="ApplyOptions.Values"/>) and the setup that asks.</param>
    /// <param name="improves">Tunero recommends every one of them, so the result says "improved" (<see cref="ChangeSheet.Improves"/>).</param>
    public async Task<IReadOnlyList<BatchItemResult>> ApplyBatchAsync(IReadOnlyList<TweakDefinition> tweaks, string title, string summary, ApplyOptions with, bool improves = false) =>
        (await ApplyTickedAsync(tweaks, title, summary, with, improves)).Results;

    /// <summary>The same, and what the user left out.</summary>
    internal Task<TickedRun> ApplyTickedAsync(IReadOnlyList<TweakDefinition> tweaks, string title, string summary, ApplyOptions with, bool improves = false) =>
        tweaks.Count == 0 ? Task.FromResult(TickedRun.None) : InSheetAsync("apply batch", async slot =>
    {
        if (await RefusedBySearchAsync()) return TickedRun.None;
        foreach (var t in tweaks) ChangeLogText.Remember(t);
        var request = await BatchRequestAsync(tweaks, title, summary, with, improves);
        if (await AskAsync(request, slot) is null) return TickedRun.None;
        var ticked = request.Sheet!.Ticked.Select(r => r.Tweak).ToList();
        if (await RunBatchAsync(ticked, request.Sheet, with) is not { } results) return TickedRun.None;
        return new TickedRun(results, request.Sheet.NotTicked.Select(r => r.Tweak).ToList()) { Decided = results.Count == ticked.Count };
    }, TickedRun.None);

    /// <summary>
    /// The confirmed changes: the bar at the bottom, the restore point question, the changes and their result line. Null when
    /// nothing was tried, because the user cancelled at that question or no restore point came of it.
    /// </summary>
    /// <param name="beforeRefresh">Runs after the changes and before the window reads the PC again.</param>
    private async Task<IReadOnlyList<BatchItemResult>?> RunBatchAsync(IReadOnlyList<TweakDefinition> tweaks, ChangeSheet sheet, ApplyOptions with, Func<Task>? beforeRefresh = null)
    {
        // Stop ends the batch after the change that runs: every change is applied whole or not at all.
        using var stop = new CancellationTokenSource();
        using var work = Work.Begin(Loc.Instance["Work_Apply"], stop, inSheet: () => sheet.IsShown);
        sheet.Begin(Loc.Instance["Work_Apply"], Work.StopCommand, tweaks);
        var steps = StepsOf(work, sheet);
        var protection = new Protection(services.RestorePoints);
        var options = with with { ExpertMode = expertMode(), RestorePointStarting = protection.Read };
        var outcome = await ApplyTogetherAsync(tweaks, options, protection, steps, stop.Token);
        // Cancelled at the restore point question: nothing was changed, like a cancelled confirmation (Import then stops too).
        if (outcome is null)
        {
            sheet.Close();
            return null;
        }
        if (outcome.StoppedForRestorePoint)
        {
            // Enabling System Protection did not lead to a restore point: the batch stopped before changing anything.
            Report(Loc.Instance["Result_NoRestorePoint"], InfoBarSeverity.Warning, sheet);
            sheet.Finish(Loc.Instance["Result_NoRestorePoint"]);
            return null;
        }
        Finished(outcome, tweaks.Count, sheet);
        if (beforeRefresh is not null) await beforeRefresh();
        // Several changes at once: null makes the app read everything again (a single page-level item would not).
        if (outcome.Applied > 0 || outcome.Failed > 0) Changed?.Invoke(this, tweaks.Count == 1 ? tweaks[0] : null);
        return outcome.Results;
    }

    /// <summary>
    /// Applies what goes together as one batch and then each change that has a confirmation of its own: its tick was that
    /// confirmation. Null when the user cancelled at the restore point question before anything was changed.
    /// </summary>
    private async Task<BatchOutcome?> ApplyTogetherAsync(IReadOnlyList<TweakDefinition> tweaks, ApplyOptions options, Protection protection,
        IProgress<BatchStep> steps, CancellationToken stop)
    {
        var (together, single) = (tweaks.Where(t => !AsksAlone(t, options)).ToList(), tweaks.Where(t => AsksAlone(t, options)).ToList());
        var outcome = new BatchOutcome([]);
        if (together.Count > 0)
        {
            outcome = await Session.ApplyBatchAsync(together, facts(), options, () => protection.Ask(dialogs), steps, stop);
            if (outcome.Results.Count == 0 && !outcome.Stopped) return null;
            if (outcome.StoppedForRestorePoint) return outcome;
        }
        var results = outcome.Results.ToList();
        foreach (var t in single)
        {
            if (stop.IsCancellationRequested) break;
            var done = results.Count;
            steps.Report(new BatchStep(done, tweaks.Count, t) { Applied = results.LastOrDefault() });
            var own = options with
            {
                AcknowledgeAntiCheat = true,
                RestorePointStarting = () =>
                {
                    steps.Report(new BatchStep(done, tweaks.Count, t, RestorePoint: true));
                    options.RestorePointStarting?.Invoke();
                },
            };
            if (await Session.ApplyAsync(t, facts(), own, () => protection.Ask(dialogs)) is not { } result)
            {
                if (results.Count == 0) return null;
                break;
            }
            results.Add(new BatchItemResult(t, result));
            if (result.Outcome == ApplyOutcome.NeedsRestorePointDecision) break;
        }
        return new BatchOutcome(results) { Stopped = outcome.Stopped || results.Count < tweaks.Count };
    }

    /// <summary>The results of a batch, in the rows, for the pages and in the result line.</summary>
    /// <param name="undone">What a switch of setups took back in the same run.</param>
    private void Finished(BatchOutcome outcome, int asked, ChangeSheet sheet, UndoAllOutcome? undone = null)
    {
        foreach (var (t, result) in outcome.Results) sheet.RowOf(t)?.Ended(result);
        Applied?.Invoke(this, new AppliedChanges(outcome.Results)
            { IsBatch = true, NotStarted = outcome.Stopped ? asked - outcome.Results.Count : 0, BackupsNotUpdated = outcome.BackupsNotUpdated });
        var text = outcome.Stopped
            ? Loc.Instance.Format("Result_BatchStopped", outcome.Applied, outcome.Failed, outcome.Skipped, asked - outcome.Results.Count)
            : BatchText(outcome);
        if (outcome.BackupsNotUpdated) text = $"{text} {Loc.Instance["Result_BackupsNotUpdated"]}";
        if (undone is not null) text = asked == 0 ? UndoneText(undone) : $"{UndoneText(undone)} {text}";
        Report(text, undone?.Failed > 0 ? InfoBarSeverity.Error
            : outcome.Failed > 0 || outcome.BackupsNotUpdated || outcome.Stopped ? InfoBarSeverity.Warning : InfoBarSeverity.Success, sheet);
        foreach (var r in outcome.Results.Where(r => r.Result.Outcome == ApplyOutcome.Applied && r.Tweak is { SignOut: true, Restart: false })) NoteSignOut(r.Tweak, on: true);
        sheet.Finish();
    }

    // ---------------- undo ----------------

    /// <summary>Confirms and undoes one tweak from its backup.</summary>
    /// <param name="sayLeft">The result says how many changes are still active (the Changes page, where the row goes away).</param>
    public Task<bool> UndoAsync(TweakDefinition t, bool sayLeft = false) => InSheetAsync($"undo {t.Id}", async slot =>
    {
        ChangeLogText.Remember(t);
        var lang = Loc.Instance.Language;
        TweakBackup? backup;
        try
        {
            backup = services.Store.Get(t.Id);
        }
        catch (BackupUnreadableException ex)
        {
            Report(Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
            return false;
        }
        if (backup is null)
        {
            Report(services.Store.IsDamaged(t.Id)
                ? Labels.Current.Get(lang, "block.backupDamaged") + services.Store.DamagedFile(t.Id)
                : Loc.Instance["Tweak_NoBackup"], InfoBarSeverity.Warning);
            return false;
        }
        var request = UndoRequestFor(t, backup);
        if (await AskAsync(request, slot) is null) return false;
        var sheet = request.Sheet!;
        using var work = Work.Begin(Loc.Instance["Work_UndoOne"], duration: Durations.For(t), inSheet: () => sheet.IsShown);
        work.Indeterminate(sheet.Rows[0].Title);
        sheet.Begin(Loc.Instance["Work_UndoOne"]);
        sheet.Step(new BatchStep(0, 1, t));
        try
        {
            var result = await Session.UndoAsync(t);
            sheet.RowOf(t)?.Ended(result);
            NoteSignOut([(t, result)]);
            var text = UndoneText(sheet.Rows[0].Title, result);
            if (sayLeft && result.Success)
                text = $"{text.TrimEnd('.')}. {Loc.Instance.Format("Changes_Left", await Task.Run(() => services.Store.Active().Count))}";
            Report(text, !result.Success ? InfoBarSeverity.Error : result.AlreadyRevertedByWindows.Count > 0 ? InfoBarSeverity.Informational : InfoBarSeverity.Success, sheet);
            sheet.Finish();
            return result.Success;
        }
        finally
        {
            // Also after a failure: part of it may be undone, and the Changes page must show what is left.
            Changed?.Invoke(this, t);
        }
    }, false);

    /// <summary>The question before one undo (also used by the --confirm-shot developer switch): one sentence, and the values with it.</summary>
    internal ConfirmRequest UndoRequestFor(TweakDefinition t, TweakBackup backup)
    {
        var lang = Loc.Instance.Language;
        var row = UndoRowFor(t, backup);
        var warnings = t.IsBootCritical ? new List<string> { Labels.Current.Get(lang, "undo.bootCritical") } : [];
        return new ConfirmRequest(Loc.Instance.Format("Sheet_UndoTitle", row.Title), FullView() ? Labels.Current.Get(lang, "undo.reversible") : Loc.Instance["Sheet_UndoOne"], [.. row.Values], UndoBadges([t]), warnings, null, true)
        {
            Duration = Durations.For(t), Sheet = NewSheet([row], isBatch: false, undoes: true),
        };
    }

    /// <summary>
    /// Undoes every change this app made (one confirmation, unless the caller already asked: the uninstall).
    /// <paramref name="incompleteNote"/> is added to the message when not everything was undone; it is part of the
    /// runner's own message because the rescan after the change shows that message again.
    /// </summary>
    public Task<bool> UndoAllAsync(bool confirm = true, string? incompleteNote = null) => InSheetAsync("undo all", async slot =>
    {
        var backups = await Task.Run(() =>
        {
            var all = services.Store.All();
            // The undo deletes the backups that hold run-time tweaks: keep their titles for the change log.
            return all.Select(b => (Backup: b, Tweak: services.Engine.Resolve(b))).ToList();
        });
        foreach (var (_, t) in backups)
            if (t is not null) ChangeLogText.Remember(t);
        if (backups.Count == 0) return false;
        ChangeSheet? sheet = null;
        if (confirm)
        {
            var request = UndoAllRequest(backups);
            if (await AskAsync(request, slot) is null) return false;
            sheet = request.Sheet!;
        }
        // No Stop: the uninstall undoes everything before it removes the app, and must not end up with half of it.
        using var work = Work.Begin(Loc.Instance["Work_UndoAll"], inSheet: () => sheet?.IsShown == true);
        sheet?.Begin(Loc.Instance["Work_UndoAll"]);
        try
        {
            // All of it also covers what no list can show (a backup that cannot be read, the setup that is on).
            var outcome = sheet is { NotTicked.Count: > 0 }
                ? await Session.UndoSetAsync(sheet.Ticked.Select(r => r.Tweak).ToList(), StepsOf(work, sheet))
                : await Session.UndoAllAsync(StepsOf(work, sheet));
            foreach (var (t, result) in outcome.Results) sheet?.RowOf(t)?.Ended(result);
            NoteSignOut(outcome.Results);
            if (outcome.Failed == 0) Report(ToFinish(Loc.Instance.Format("Result_UndoAll", outcome.Results.Count), outcome.Restart, outcome.SignOut), InfoBarSeverity.Success, sheet);
            else Report((ToFinish(UndoAllIncompleteText(outcome), outcome.Restart, outcome.SignOut) + " " + incompleteNote).TrimEnd(), InfoBarSeverity.Error, sheet);
            sheet?.Finish();
            return outcome.Failed == 0;
        }
        finally
        {
            Changed?.Invoke(this, null);
        }
    }, false);

    /// <summary>
    /// Undo all asks with the list the other undos show, the changes by name and every value that goes back, and names the
    /// apps that were removed: they are no change with a value to write back, and people expect them to return.
    /// </summary>
    /// <param name="appsGone">The removed apps to name; null: those of this PC.</param>
    internal ConfirmRequest UndoAllRequest(IReadOnlyList<(TweakBackup Backup, TweakDefinition? Tweak)> backups, IReadOnlyList<string>? appsGone = null)
    {
        // The newest first, in the order the engine undoes them.
        var rows = backups.Select(x => x.Tweak is { } t ? UndoRowFor(t, x.Backup)
            : new SheetRow(Undescribed(x.Backup.TweakId), x.Backup.TweakId, takesBack: true) { Values = services.Engine.Saved(x.Backup) }).ToList();
        var tweaks = backups.Select(x => x.Tweak).OfType<TweakDefinition>().ToList();
        var gone = appsGone ?? AppsGone();
        return UndoRequest(Loc.Instance["UndoAll_Title"], Loc.Instance["UndoAll_Text"], rows, UndoBadges(tweaks),
            gone.Count == 0 ? null : Loc.Instance.Format("Sheet_AppsGone", string.Join(", ", gone)));
    }

    /// <summary>A change this version does not describe: it has a row and the engine says why it stays.</summary>
    private static TweakDefinition Undescribed(string id) => new()
    {
        Id = id, Category = "Retired", Docs = "retired", Hidden = true, Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] }, Actions = [],
    };

    private ConfirmRequest UndoRequest(string title, string summary, IReadOnlyList<SheetRow> rows, IReadOnlyList<Badge> badges, string? gone = null)
    {
        var tweaks = rows.Select(r => r.Tweak).ToList();
        var warnings = tweaks.Exists(t => t.IsBootCritical) ? new List<string> { Labels.Current.Get(Loc.Instance.Language, "undo.bootCritical") } : [];
        return new ConfirmRequest(title, summary, LinesOf(rows), badges, warnings, null, true)
        {
            Items = rows.Select(r => new ConfirmItem(r.Title)).ToList(),
            Duration = Durations.For(tweaks),
            Sheet = NewSheet(rows, isBatch: true, undoes: true, gone: gone),
        };
    }

    /// <summary>
    /// Undoes several changes of this app after one confirmation listing every value that goes back (the Tweaks page's
    /// selection, a group of the Changes page, a run that was cut off). Returns the tweaks it tried; one without a readable
    /// backup is left out and stays selected.
    /// </summary>
    /// <param name="title">The confirmation's title; null: the selection's.</param>
    /// <param name="note">What the confirmation says before anything else: which of the picked rows it leaves out.</param>
    public Task<IReadOnlyList<TweakDefinition>> UndoBatchAsync(IReadOnlyList<TweakDefinition> tweaks, string? title = null, string? note = null) =>
        tweaks.Count == 0 ? Task.FromResult<IReadOnlyList<TweakDefinition>>([]) : InSheetAsync<IReadOnlyList<TweakDefinition>>("undo batch", async slot =>
    {
        foreach (var t in tweaks) ChangeLogText.Remember(t);
        var backups = await Task.Run(() => WithBackup(tweaks));
        if (backups.Count == 0)
        {
            Report(Loc.Instance["Tweak_NoBackup"], InfoBarSeverity.Warning);
            return [];
        }
        // The newest first, as Undo all does.
        var rows = backups.OrderByDescending(x => x.Backup.LastApplied).Select(x => UndoRowFor(x.Tweak, x.Backup)).ToList();
        var badges = UndoBadges(rows.Select(r => r.Tweak));
        var summary = FullView() ? Labels.Current.Get(Loc.Instance.Language, "undo.reversible") : Loc.Instance["Sheet_UndoMany"];
        var request = UndoRequest(title ?? Loc.Instance["Tweaks_PickedUndoTitle"], note is null ? summary : $"{note}\n{summary}", rows, badges);
        if (await AskAsync(request, slot) is null) return [];

        var sheet = request.Sheet!;
        var ticked = sheet.Ticked.Select(r => r.Tweak).ToList();
        using var work = Work.Begin(Loc.Instance["Work_UndoPicked"], inSheet: () => sheet.IsShown);
        sheet.Begin(Loc.Instance["Work_UndoPicked"]);
        try
        {
            var outcome = await Session.UndoSetAsync(ticked, StepsOf(work, sheet));
            Took(sheet, outcome);
            sheet.Finish();
        }
        finally
        {
            // Also after a failure: part of it may be undone, and the Changes page must show what is left.
            Changed?.Invoke(this, null);
        }
        return ticked;
    }, []);

    /// <summary>What the change would write on this PC now; reads only.</summary>
    internal IReadOnlyList<ChangeLine> Values(TweakDefinition t) => services.Engine.Preview(t);

    /// <summary>The changes with a backup that can be read.</summary>
    private List<(TweakDefinition Tweak, TweakBackup Backup)> WithBackup(IEnumerable<TweakDefinition> tweaks)
    {
        var found = new List<(TweakDefinition, TweakBackup)>();
        foreach (var t in tweaks)
        {
            try
            {
                if (services.Store.Get(t.Id) is { } backup) found.Add((t, backup));
            }
            catch (BackupUnreadableException)
            {
                // Listed on the Changes page with its reason.
            }
        }
        return found;
    }

    // ---------------- setups ----------------

    /// <summary>
    /// Switches to a setup after one sheet with two groups: what it turns on and what an earlier setup turned on and goes
    /// back. A change with a confirmation of its own has no tick until the user gives it one. Null when nothing was tried:
    /// cancelled, refused (the result line says why), or another change runs.
    /// </summary>
    public Task<SetupOutcome?> SwitchSetupAsync(SetupPlan plan) => InSheetAsync<SetupOutcome?>($"switch to setup {plan.Setup.Name}", async slot =>
    {
        if (await RefusedBySearchAsync()) return null;
        if (plan.IsEmpty)
        {
            Report(Loc.Instance.Format("Sheet_SetupIsOn", plan.Setup.Name));
            return null;
        }
        var request = await SetupRequestAsync(plan);
        if (await AskAsync(request, slot) is null) return null;

        var sheet = request.Sheet!;
        var ticked = sheet.Ticked.Select(r => r.Tweak).ToHashSet();
        var chosen = plan with
        {
            Apply = plan.Apply with { Together = [.. plan.Apply.Together.Where(ticked.Contains)], OneByOne = [.. plan.Apply.OneByOne.Where(ticked.Contains)] },
            Undo = [.. plan.Undo.Where(ticked.Contains)],
        };
        using var stop = new CancellationTokenSource();
        using var work = Work.Begin(Loc.Instance["Sheet_Switching"], stop, inSheet: () => sheet.IsShown);
        sheet.Begin(Loc.Instance["Sheet_Switching"], Work.StopCommand);
        var steps = StepsOf(work, sheet);
        var protection = new Protection(services.RestorePoints);
        var options = new ApplyOptions { ExpertMode = expertMode(), RestorePointStarting = protection.Read, Setup = plan.Setup.Name };
        var outcome = await Session.SwitchSetupAsync(chosen, facts(), options, () => protection.Ask(dialogs), steps, stop.Token);
        if (outcome.Cancelled)
        {
            sheet.Close();
            return null;
        }
        if (outcome.Refused is { } refused)
        {
            var why = BlockText(refused, Loc.Instance.Language, !FullView());
            Report(why, InfoBarSeverity.Warning, sheet);
            sheet.Finish(why);
            return null;
        }
        foreach (var (t, result) in outcome.Undone.Results) sheet.RowOf(t)?.Ended(result);
        if (chosen.Apply.OneByOne.Count > 0)
        {
            // The question about the restore point was answered before the first undo. Stopped before them, none of them is done.
            var singles = outcome.Applied.Stopped || stop.IsCancellationRequested ? null
                : await ApplyTogetherAsync(chosen.Apply.OneByOne, options with { ContinueWithoutRestorePoint = true }, protection, steps, stop.Token);
            outcome = outcome with { Applied = new BatchOutcome([.. outcome.Applied.Results, .. singles?.Results ?? []]) { Stopped = singles is null or { Stopped: true } } };
            if (!outcome.Applied.Stopped) Session.NoteSwitched(plan.Setup.Name);
        }
        NoteSignOut(outcome.Undone.Results);
        Finished(outcome.Applied, chosen.Apply.Together.Count + chosen.Apply.OneByOne.Count, sheet, outcome.Undone.Results.Count > 0 ? outcome.Undone : null);
        Changed?.Invoke(this, null);
        return outcome;
    }, null);

    /// <summary>The question before a switch (also used by the --confirm-as developer switch).</summary>
    /// <param name="takesBack">The changes to undo with their backups; null: read from this PC.</param>
    internal async Task<ConfirmRequest> SetupRequestAsync(SetupPlan plan, IReadOnlyList<(TweakDefinition Tweak, TweakBackup Backup)>? takesBack = null)
    {
        var lang = Loc.Instance.Language;
        var options = new ApplyOptions();
        var rows = await Task.Run(() => plan.Apply.Together.Concat(plan.Apply.OneByOne).Select(t => RowFor(t, options, Loc.Instance["Sheet_TurnsOn"]))
            .Concat((takesBack ?? WithBackup(plan.Undo)).Select(x => UndoRowFor(x.Tweak, x.Backup, Loc.Instance["Sheet_TakesBack"]))).ToList());
        foreach (var row in rows) ChangeLogText.Remember(row.Tweak);
        var skipped = plan.Apply.Skipped.Where(s => s.Reason != SkipReason.AlreadySet).ToList();
        return new ConfirmRequest(Loc.Instance.Format("Sheet_SetupTitle", plan.Setup.Name), Loc.Instance["Sheet_SetupText"], LinesOf(rows), [],
            skipped.Count == 0 ? [] : [Loc.Instance.Format("Sheet_SetupSkipped", string.Join("; ", skipped.Select(s => $"{ImportChecklist.TitleOf(s, lang)} ({ImportChecklist.ReasonOf(s, lang).TrimEnd('.')})")))], null, false)
        {
            Items = rows.Select(r => new ConfirmItem(r.Title)).ToList(),
            Duration = Durations.For(rows.Select(r => r.Tweak)), Note = RestorePointNote(), Primary = Loc.Instance["Sheet_Switch"],
            Sheet = NewSheet(rows, isBatch: true, setup: plan.Setup.Name),
        };
    }

    // ---------------- changes no longer in place ----------------

    /// <summary>
    /// The changes no longer in place, to decide about each in one confirmation with check boxes and values. The ticked ones that
    /// go together are applied again in one batch, the others are recorded as left as they are, and the ticked ones with a
    /// confirmation of their own come back for <see cref="ApplyAsync(TweakDefinition)"/>. Null when nothing was decided: cancelled here or at the
    /// restore point question, refused by a search for a cause, or another change runs.
    /// </summary>
    public Task<ResetDecision?> DecideResetAsync(ResetChecklist list) => InSheetAsync<ResetDecision?>("decide about changes no longer in place", async slot =>
    {
        if (await RefusedBySearchAsync()) return null;
        var request = await ResetRequestAsync(list);
        if (await AskAsync(request, slot) is null) return null;

        var left = new LeftChanges([], []);
        async Task RecordLeftAsync()
        {
            if (list.NotTicked is { Count: > 0 } not) left = await RecordAsync(not.Select(r => r.Key).ToList(), true);
        }
        var ticked = list.Ticked.Select(r => r.Tweak).ToList();
        var together = ticked.Where(t => !AsksAlone(t)).ToList();
        // The left ones are recorded before the window reads the PC again, so that it does not list them once more.
        if (together.Count == 0)
        {
            await RecordLeftAsync();
            // Nothing is changed here: what asks once more has its own sheet, and the bar says the rest.
            request.Sheet!.Close();
        }
        else if (await RunBatchAsync(together, request.Sheet!, new ApplyOptions(), RecordLeftAsync) is null) return null;
        return new ResetDecision(left, ticked.Where(AsksAlone).ToList(), together.Count > 0);
    }, null);

    /// <summary>The confirmation with the list of changes that are no longer in place and their values (also used by the --drift-shot developer switch).</summary>
    internal async Task<ConfirmRequest> ResetRequestAsync(ResetChecklist list)
    {
        var values = await Task.Run(() => list.Rows.Select(r => services.Engine.Preview(r.Tweak)).ToList());
        foreach (var (row, lines) in list.Rows.Zip(values))
        {
            row.Values = lines;
            ChangeLogText.Remember(row.Tweak);
        }
        var rows = list.Rows.Select(r => new SheetRow(r.Tweak, FullView() ? r.Title : ShownTitle(r.Tweak), pick: r)
        {
            Notice = r.Text, Tags = r.CanTick ? TagsOf(r.Tweak) : [], Values = r.Values, Note = r.CanTick ? r.Note : null, Blocked = r.CanTick ? null : r.Note ?? r.Text,
        }).ToList();
        return new ConfirmRequest(Loc.Instance["Drift_ChooseTitle"], Loc.Instance["Drift_ChooseIntro"], [], [], [], null, false)
        {
            Choices = list, Note = RestorePointNote(), Footer = Loc.Instance["Drift_ChooseFooter"],
            Sheet = new ChangeSheet(rows, isBatch: true)
            {
                ShowsValues = FullView(), Restart = RestartWindows, SignOut = SignOut, GoText = () => list.Primary, GoesWithoutTicks = true,
            },
        };
    }
}
