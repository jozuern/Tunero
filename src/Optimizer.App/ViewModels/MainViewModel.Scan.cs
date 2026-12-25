using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Logging;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public sealed partial class MainViewModel
{
    /// <summary>The scan that runs now, or a finished task.</summary>
    public Task ScanInProgress => _state.ScanInProgress;

    /// <summary>
    /// One scan at a time (<see cref="ScanState.ScanAsync"/>): a call while a scan runs asks for one more scan after it
    /// and returns the task that ends after both. The command (Scan again, F5) is off meanwhile: a second click would only
    /// have the same read twice. The quick rescan after a change does not turn it off, because it reads only a part.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    public Task ScanAsync() => _state.ScanAsync();

    /// <summary>The scan state changed: the status, the observable properties and the rows that show it follow.</summary>
    private void OnScanUpdated(ScanUpdate update)
    {
        Profile = _state.Profile;
        var refresh = _state.IsRefresh;
        switch (update)
        {
            case ScanUpdate.Started:
                IsScanning = true;
                _scansOutcome = _before is not null;
                ScanStatus = Loc.Instance["Scan_Running"];
                // The quick rescan leaves the last result on the page until its own is there.
                if (!refresh) Headline = Loc.Instance["Headline_Scanning"];
                break;
            case ScanUpdate.StatesRead:
                InspectorItem.ClearMarkdownCache();
                break;
            case ScanUpdate.Scanned:
                var rows = System.Diagnostics.Stopwatch.StartNew();
                NoteRestart();
                NoteOutcome();
                Rebuild();
                foreach (var page in Views.PageRegistry.All.Where(p => p.FollowsScan).SelectMany(p => p.ViewModels(this))) page.OnProfileChanged();
                Log.Debug("scan", "rows built", new { ms = rows.ElapsedMilliseconds });
                OnPartsShown();
                break;
            case ScanUpdate.Ended:
                var error = _state.ScanFailed ? Loc.Instance["Scan_Failed"] : null;
                ScanFailed = error is not null;
                if (!ScanFailed) _firstResult.TrySetResult();
                IsScanning = false;
                ScanStatus = error ?? Loc.Instance["Scan_Idle"];
                // Without a result nothing else takes "Scanning" back.
                if (error is not null) Headline = HeadlineText(Profile);
                OnPropertyChanged(nameof(LogFile));
                // The pane footer shows the scan status only while a scan runs: an error goes to the result bar, which stays.
                if (error is not null) ShowResult(error, InfoBarSeverity.Error);
                // F5 starts a scan with nothing to hear at its end: the verdict changes on the Overview, silently. The quick
                // rescan nobody asked for: its end cut off "Applied" and what still has to be done (RescanAsync says what changed).
                else if (!refresh) _system.Say(Loc.Instance.Format("Scan_Announce", Verdict));
                break;
            case ScanUpdate.TweaksRead:
                NoteLateOutcome();
                Rebuild();
                break;
            case ScanUpdate.FindingsChanged:
                NoteLateOutcome();
                // A finding's document built before holds its old facts.
                InspectorItem.ClearMarkdownCache();
                RebuildFindings();
                OnPartsShown();
                break;
        }
    }

    /// <summary>Picker entries in the current language: the profiles this PC offers (laptop profiles only on laptops).</summary>
    private void BuildProfileOptions()
    {
        var options = _catalog.Profiles.Profiles.Where(p => p.IsAvailable(_state.Facts))
            .Select(p => new ProfileOption(p.Id, ProfileName(p), Loc.Instance[$"ProfileDesc_{p.Id}"],
                Enum.TryParse<SymbolRegular>(p.Icon, out var icon) ? icon : SymbolRegular.Games24))
            .ToList();
        // Replacing the list while a combo box is changing its selection would blank it: only when the entries differ.
        if (!options.SequenceEqual(ProfileOptions))
        {
            ProfileOptions.Clear();
            foreach (var o in options) ProfileOptions.Add(o);
            _services.Search.UpdateProfiles(options.Select(o => o.Id));
        }
        // Set the field directly: the change handler is for user choices.
#pragma warning disable MVVMTK0034
        _selectedProfile = ProfileOptions.FirstOrDefault(o => o.Id == _state.Usage.Id);
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(SelectedProfile));
        ProfileInfo = Loc.Instance[$"ProfileDesc_{_state.Usage.Id}"] + Environment.NewLine + Environment.NewLine
            + ProfileWhy(_state.Usage.Id, _state.Suggested?.Id, desktop: _state.Facts.Get("system.laptop") is false);
        SuggestedProfileText = _state.Suggested is { } s && s.Id != _state.Usage.Id && Profile is not null ? Loc.Instance.Format("Profile_Suggested", ProfileName(s)) : null;
    }

    /// <summary>The changes no longer in place in one list with check boxes: apply again, or leave as they are.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task ChooseDriftAsync() => Runner.InTurnAsync(async () =>
    {
        if (_state.Drift.Count == 0)
        {
            await NothingLeftToDo();
            return;
        }
        using var run = _services.History.BeginRun(reapply: true);
        using var reported = new ReportedResults(Runner);
        var line = await DecideAsync(Runner, new ResetChecklist(_state.Drift, ExpertMode), reported, () => CurrentPage == Page.Overview);
        // Nothing was written: the list of the changes no longer in place is read again here, else by the scan after the change.
        if (line.Decided && !reported.Changed) await AfterLeavingAsync();
        if (line.Text is not { } text) return;
        ShowResult(text.Text, text.Severity);
        ResultShowsChanges = true;
    });

    /// <summary>
    /// Asks with the list, applies what is ticked (together, then one by one what has a confirmation of its own; cancelling
    /// that leaves the change open) and returns the line about it: what the runner reported and what was left as it is. A
    /// failure stays in it. No text when the runner's own message says it all, not decided when the list was cancelled.
    /// </summary>
    /// <param name="cardTells">The Overview's result card names what the batch did: the line then leaves it out.</param>
    internal static async Task<(ResultMessage? Text, bool Decided)> DecideAsync(ChangeRunner runner, ResetChecklist list, ReportedResults reported, Func<bool> cardTells)
    {
        if (await runner.DecideResetAsync(list) is not { } decision) return (null, false);
        if (decision.Applied && cardTells()) reported.Clear();
        foreach (var t in decision.OneByOne) await runner.ApplyAsync(t);
        if (LeftResult(decision.Left, id => list.Rows.First(r => r.Key == id).Title) is { } left) reported.Add(left.Text, left.Severity);
        return (reported.Line, true);
    }

    /// <summary>
    /// "Left as they are: 3. Tunero does not mention them again; you find them on Changes.", and what could not be saved; a
    /// single one by its name. Null when there was nothing to decide any more.
    /// </summary>
    private static ResultMessage? LeftResult(LeftChanges changes, Func<string, string> title)
    {
        var texts = new[] { Text(changes.Saved, "Drift_LeftOne", "Drift_Left"), Text(changes.NotSaved, "Drift_NotSavedOne", "Drift_NotSaved") }.OfType<string>().ToList();
        return texts.Count == 0 ? null : new ResultMessage(string.Join(" ", texts), changes.NotSaved.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Informational);

        string? Text(IReadOnlyList<string> ids, string one, string several) => ids.Count switch
        {
            0 => null,
            1 => Loc.Instance.Format(one, title(ids[0])),
            var n => Loc.Instance.Format(several, n),
        };
    }

    /// <summary>
    /// Every change an info bar names stays as it is. <paramref name="bar"/> says which bar: the changes that went when
    /// Windows was set back have their own (<see cref="SetBackBar"/>).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task LeaveDriftAsync(string? bar) => LeaveAsync(_state.Drift.Where(d => d.WindowsSetBack == (bar == SetBackBar)).Select(d => d.Tweak.Id).ToList());

    private const string SetBackBar = "setBack", ResetBar = "reset";

    /// <summary>One change stays as it is, from its row on the Changes page or the info bar about it alone.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task LeaveRecordAsync(string tweakId) => LeaveAsync([tweakId]);

    /// <summary>Of the changes named when the button was pressed, the ones that are still not in place once it is this one's turn.</summary>
    private Task LeaveAsync(IReadOnlyCollection<string> ids) => Runner.InTurnAsync(async () =>
    {
        var open = _state.Drift.Where(d => ids.Contains(d.Tweak.Id)).ToList();
        if (open.Count > 0)
        {
            if (await Runner.LeaveAsync(open.Select(d => d.Tweak.Id).ToList()) is not { } left) return;
            await AfterLeavingAsync();
            if (LeftResult(left, id => Runner.Title(open.First(d => d.Tweak.Id == id).Tweak)) is { } text)
            {
                ShowResult(text.Text, text.Severity);
                ResultShowsChanges = true;
                return;
            }
        }
        await NothingLeftToDo();
    });

    /// <summary>Which changes are left as they are is in their backups: both are read again, nothing else has changed.</summary>
    private async Task AfterLeavingAsync()
    {
        await _state.RefreshTweaksAsync();
        await RefreshChangesStateAsync();
        Rebuild();
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ReapplyRecordAsync(string tweakId)
    {
        using var run = _services.History.BeginRun(reapply: true);
        if (ResolveTweak(tweakId) is { } t) await Runner.ApplyAsync(t);
    }
}
