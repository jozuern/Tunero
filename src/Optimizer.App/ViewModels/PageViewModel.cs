using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Network;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>Shared plumbing: lazy first load, busy state, the owner for results and the inspector.</summary>
public abstract partial class PageViewModel : ObservableObject
{
    private Task? _load;

    protected PageViewModel(IPageHost owner)
    {
        Owner = owner;
        // What a page read may no longer be true after any change (a switch on the page changes only its own row).
        owner.Runner.Changed += (_, change) =>
        {
            _dataStale = true;
            if (AffectedBy(change)) _readOnOpen = true;
        };
    }

    protected IPageHost Owner { get; }

    /// <summary>
    /// The pages that show this view model's lists. Pages are read ahead in the background: a load that fails there says
    /// nothing on another page and reads again when one of these opens.
    /// </summary>
    protected abstract IReadOnlyList<Page> ShownOn { get; }

    /// <summary>A change was made since the last full load: a language switch reads the page again instead of relabeling.</summary>
    private bool _dataStale;

    /// <summary>
    /// A change elsewhere touched what this page lists (<see cref="AffectedBy"/>): opening the page reads it again, or its
    /// rows and switches would keep a state that is gone. Apart from <see cref="_dataStale"/>, which every change sets: a
    /// slow list is not read again for a change of something else.
    /// </summary>
    private bool _readOnOpen;

    /// <summary>Whether a change can alter what the page lists; null: several at once (Undo all, an import), so for such a page yes.</summary>
    protected virtual bool AffectedBy(TweakDefinition? change) => false;

    /// <summary>
    /// A change made on this page is on its rows: opening it again reads nothing for it. A load that runs right now may
    /// have read the state from before, so then the page stays marked.
    /// </summary>
    protected void ShowsOwnChange()
    {
        if (_running is not { IsCompleted: false }) _readOnOpen = false;
    }

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isWorking;

    /// <summary>Opening the page: the first time it reads, and again after a full load failed or a change elsewhere touched its list.</summary>
    public Task EnsureLoadedAsync() => _load is null || _loadFailed || _readOnOpen ? _load = ReloadAsync() : _load;

    /// <summary>The last full load ended in an error (see <see cref="ShownOn"/>).</summary>
    private bool _loadFailed;

    /// <summary>The page builds rows from the scan result (<see cref="MainViewModel.Profile"/>).</summary>
    protected virtual bool UsesProfile => false;

    /// <summary>The scan result the last full load used; null when it ran before the first scan finished (or after it failed).</summary>
    private Optimizer.Core.Hardware.HardwareProfile? _loadedFrom;

    /// <summary>
    /// A scan brought a new result: a page that loaded without one reads again; the others update what they show from it
    /// (<see cref="ProfileUpdated"/>).
    /// </summary>
    public void OnProfileChanged()
    {
        if (!UsesProfile || _load is null || Owner.Profile is null) return;
        if (_loadedFrom is null)
        {
            // A load that waits for this scan reads its result itself: a reload now would only run it a second time.
            if (!_waitingForScan) ReloadAsync().Forget($"{GetType().Name} reload with the scan result");
        }
        else
        {
            ProfileUpdated();
        }
    }

    /// <summary>A load waits for the first scan's result (<see cref="RunOnceAsync"/>).</summary>
    private bool _waitingForScan;

    /// <summary>After a later scan, for pages whose rows come from the scan result alone (cheap to build again).</summary>
    protected virtual void ProfileUpdated()
    {
    }

    /// <summary>The page was opened (or its data loaded ahead) at least once.</summary>
    protected bool WasLoaded => _load is not null;

    /// <summary>
    /// Runs a page operation that changes the system (see <see cref="Services.ChangeRunner.RunExclusiveAsync"/>): the page
    /// shows it as working, no tweak, scan or update runs at the same time, and an error is logged and shown.
    /// </summary>
    /// <param name="slow">The banner says that it can take several minutes.</param>
    /// <param name="duration">Another wording for that (<see cref="Durations"/>), such as DISM's wait for Windows updates.</param>
    protected Task<bool> RunWorkAsync(string what, Func<Task> work, bool slow = false, string? duration = null) =>
        RunWorkAsync(what, Loc.Instance["Busy"], _ => work(), slow: slow, duration: duration);

    /// <summary>The same with the progress banner titled <paramref name="title"/>, and Stop when <paramref name="stop"/> is given.</summary>
    protected async Task<bool> RunWorkAsync(string what, string title, Func<Services.WorkProgress.Scope, Task> work, CancellationTokenSource? stop = null, bool slow = false,
        string? duration = null)
    {
        IsWorking = true;
        try
        {
            return await Owner.Runner.RunExclusiveAsync(what, title, work, stop, slow, duration);
        }
        finally
        {
            IsWorking = false;
            _dataStale = true;
        }
    }

    /// <summary>
    /// Before a confirmation: another change or an app update runs, so the user is told now instead of after reading and
    /// confirming the question. A scan alone is no reason, the change waits for it; the runner checks again after the dialog.
    /// </summary>
    protected bool RefusedAsBusy()
    {
        if (!ChangeGate.Instance.Busy && !ChangeGate.Instance.Updating) return false;
        Owner.ShowResult(Loc.Instance["Change_Busy"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
        return true;
    }

    partial void OnIsLoadingChanged(bool value) => LoadingChanged();

    partial void OnIsWorkingChanged(bool value) => WorkingChanged();

    /// <summary>For commands that must not start while the page's own work (<see cref="RunWorkAsync(string, Func{Task})"/>) runs.</summary>
    protected virtual void WorkingChanged()
    {
    }

    /// <summary>For "nothing found" texts that must stay hidden while the page still loads.</summary>
    protected virtual void LoadingChanged()
    {
    }

    /// <summary>
    /// After a language switch: a page that was opened builds its rows again in the new language, from the data it
    /// already read (<see cref="RelabelAsync"/>).
    /// </summary>
    public void OnLanguageChanged()
    {
        if (_load is not null) RunAsync(fullLoad: false).Forget($"{GetType().Name} language switch");
    }

    private Task? _running;
    private bool _reloadRequested;
    private bool _relabelRequested;

    /// <summary>The load that runs now, or a finished task (the --perf report waits for page loads with it).</summary>
    public Task Loading => _running ?? Task.CompletedTask;

    /// <summary>
    /// One load at a time: a reload asked for while one runs (Refresh, the first load and a reload after a change can
    /// overlap) runs once after it, so two loads never fill the same list at once.
    /// </summary>
    [RelayCommand]
    public Task ReloadAsync() => RunAsync(fullLoad: true);

    /// <summary>
    /// A relabel asked for while a load runs follows that load (its rows may be in the old language); a reload asked for
    /// during a relabel replaces the relabel.
    /// </summary>
    private Task RunAsync(bool fullLoad)
    {
        if (_running is { IsCompleted: false })
        {
            if (fullLoad) _reloadRequested = true;
            else _relabelRequested = true;
            return _running;
        }
        return _running = RunUntilCurrentAsync(fullLoad);
    }

    private async Task RunUntilCurrentAsync(bool fullLoad)
    {
        while (true)
        {
            _reloadRequested = false;
            _relabelRequested = false;
            await RunOnceAsync(fullLoad);
            if (_reloadRequested) fullLoad = true;
            else if (_relabelRequested) fullLoad = false;
            else return;
        }
    }

    private async Task RunOnceAsync(bool fullLoad)
    {
        if (_dataStale) fullLoad = true;
        // A change during this load marks the data stale again.
        if (fullLoad)
        {
            _dataStale = false;
            _readOnOpen = false;
            _loadFailed = false;
        }
        // Relabeling reads nothing: no loading state, the rows only change their text.
        if (fullLoad) IsLoading = true;
        try
        {
            // Opened while the first scan still runs: its result comes first (an empty list would read as "nothing found").
            if (fullLoad && UsesProfile && Owner.Profile is null)
            {
                _waitingForScan = true;
                try
                {
                    await Owner.ScanInProgress;
                }
                finally
                {
                    _waitingForScan = false;
                }
            }
            if (fullLoad) _loadedFrom = Owner.Profile;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await (fullLoad ? LoadAsync() : RelabelAsync());
            // For the --perf report: which page's read the background preload waits on.
            Log.Debug("page", $"{GetType().Name} {(fullLoad ? "loaded" : "relabeled")}", new { ms = watch.ElapsedMilliseconds });
        }
        catch (Exception ex)
        {
            Log.Error("ui", $"{GetType().Name} load failed", ex);
            // Opening the page (EnsureLoadedAsync) reads again; WMI, for one, cancels a query now and then.
            if (fullLoad) _loadFailed = true;
            // Only on a page that shows this list: a load that runs ahead in the background says nothing elsewhere.
            if (ShownOn.Contains(Owner.CurrentPage))
                Owner.ShowResult(Loc.Instance.Format("Page_LoadFailed", Loc.Instance[$"Nav_{Owner.CurrentPage}"], ex.Message), Wpf.Ui.Controls.InfoBarSeverity.Error);
        }
        finally
        {
            if (fullLoad) IsLoading = false;
        }
    }

    /// <summary>Reads the system and builds the rows.</summary>
    protected abstract Task LoadAsync();

    /// <summary>
    /// Builds the rows again in the current language from what <see cref="LoadAsync"/> read last. Pages whose reading is
    /// slow (tools, the startup list, folder sizes) override it; the others read again.
    /// </summary>
    protected virtual Task RelabelAsync() => LoadAsync();

    protected string Lang => Loc.Instance.Language;
}
