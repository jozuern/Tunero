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
    /// and returns the task that ends after both.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanScan))]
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
                Rebuild();
                foreach (var page in Views.PageRegistry.All.Where(p => p.FollowsScan).SelectMany(p => p.ViewModels(this))) page.OnProfileChanged();
                Log.Debug("scan", "rows built", new { ms = rows.ElapsedMilliseconds });
                OnPartsShown();
                break;
            case ScanUpdate.Ended:
                var error = _state.ScanFailed ? Loc.Instance["Scan_Failed"] : null;
                ScanFailed = error is not null;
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
                Rebuild();
                break;
            case ScanUpdate.FindingsChanged:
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

    /// <summary>Applies every reset change again (one confirmation). What needs a confirmation of its own is left for the Changes page.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ReapplyDriftAsync()
    {
        var (line, changes) = await Runner.InTurnAsync(async () =>
        {
            var (safe, individually) = _state.DriftToReapply();
            using var run = _services.History.BeginRun(reapply: true);
            return (await ReapplyAsync(Runner, safe, individually), safe.Count > 0);
        });
        if (line is null) return;
        ShowResult(line.Text, line.Severity);
        ResultShowsChanges = changes;
    }

    /// <summary>
    /// Applies what can go together and returns the line to show after it, or null when the runner's own message stays: there
    /// is nothing to add to it, or the batch did not run (cancelled, busy, no restore point). The note about the changes left
    /// out (<paramref name="individually"/>) names them and comes with the batch's result, not in its place: it hid a failure
    /// before anyone could read it.
    /// </summary>
    internal static async Task<ResultMessage?> ReapplyAsync(ChangeRunner runner, IReadOnlyList<TweakDefinition> safe, IReadOnlyList<TweakDefinition> individually)
    {
        var note = individually.Count > 0 ? Loc.Instance.Format("Drift_Individually", string.Join("; ", individually.Select(runner.Title))) : null;
        if (safe.Count == 0) return note is null ? null : new ResultMessage(note, InfoBarSeverity.Informational);
        using var reported = new ReportedResults(runner);
        var results = await runner.ApplyBatchAsync(safe, Loc.Instance["Drift_ApplyAgain"], Loc.Instance["Drift_ConfirmIntro"]);
        if (note is null || results.Count == 0) return null;
        reported.Add(note);
        return reported.Line;
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ReapplyRecordAsync(string tweakId)
    {
        using var run = _services.History.BeginRun(reapply: true);
        if (ResolveTweak(tweakId) is { } t) await Runner.ApplyAsync(t);
    }

    private static string DriftReason(DriftItem d) =>
        d.WindowsUpdatedSince ? Loc.Instance.Format("Drift_ResetUpdate", d.AppliedOn, d.Current)
        : d.WindowsSetBack ? Loc.Instance.Format("Drift_ResetSetBack", d.Current, d.AppliedOn)
        : Loc.Instance["Drift_ResetOther"];
}
