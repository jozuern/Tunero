using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Logging;
using Optimizer.Core.Media;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public sealed partial class InstallMediaViewModel
{
    // ---- build ----

    [ObservableProperty] private string? _outputPath;

    /// <summary>A path the page did not choose itself (the save dialog) stays: it is the user's.</summary>
    partial void OnOutputPathChanged(string? value)
    {
        if (value != _defaultOutput) _outputPicked = true;
        Changed();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    private bool _isBuilding;

    partial void OnIsBuildingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowFailedBar));
        Changed();
    }

    /// <summary>
    /// Build, Resume, Load choices or Discard is getting ready: Build looks at the own ISO before its review, Resume reads
    /// the saved choices and the ISO, Load checks its file, Discard deletes the saved build. Until it has started or given up,
    /// the choices stay as they are and none of the others starts (one state, so no pair of them has to guard the other).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    private bool _isPreparing;

    partial void OnIsPreparingChanged(bool value) => Changed();

    /// <summary>Nothing runs or gets ready that uses the choices: Build, Resume, Load choices and Discard may start.</summary>
    private bool CanHold => !IsBuilding && !IsPreparing;

    /// <summary>
    /// The choices stay as they are while a build runs (it uses the ones it started with and may hold the own ISO) and while
    /// Build, Resume or Load choices gets ready (<see cref="IsPreparing"/>).
    /// </summary>
    public bool CanEdit => CanHold;

    /// <summary>The space the build needs on the output drive and what is free there.</summary>
    public string? NeededText
    {
        get
        {
            if (Needed() is not { } needed) return null;
            return OutputPath is { } output && MediaChoices.IsLocalOutput(output) && _system.FreeBytes(output) is { } free
                ? Loc.Instance.Format("Media_Needed", ByteSize.Format(needed), ByteSize.Format(free), Path.GetPathRoot(output)?.TrimEnd('\\', ':'))
                : Loc.Instance.Format("Media_NeededOnly", ByteSize.Format(needed));
        }
    }

    /// <summary>
    /// Why Build is off (the first choice that is missing or wrong), or null when it can start. Null while this page's build
    /// runs too: the window's banner says so, with its own Stop.
    /// </summary>
    public string? BuildNote => IsBuilding || IsWorking ? null
        : IsPreparing ? Loc.Instance[IsReadingIso || IsReadingApps ? "Media_ReadingIso" : "Media_Preparing"]
        : Problem() is { } key ? Loc.Instance[key] : IsCleaning ? Loc.Instance["Media_CleanupRunning"] : null;

    /// <summary>The note beside the summary bar: <see cref="BuildNote"/>, unless the bar's own line says it already (no image to build from yet).</summary>
    public string? BarNote => Choices() is null ? null : BuildNote;

    /// <summary>
    /// The bar's first line at the bottom of the page: the image (<see cref="InstallMediaSummary.Bar"/>). Before there is an
    /// image to build from it says what keeps Build off.
    /// </summary>
    public string SummaryText => Choices() is { } choices
        ? InstallMediaSummary.Bar(choices, Edition!.Text, BuildLabel())
        : Problem() is { } key ? Loc.Instance[key] : Loc.Instance["Media_NeedsCatalog"];

    /// <summary>The bar's second line: what goes into the image (<see cref="InstallMediaSummary.BarChanges"/>); null when nothing does.</summary>
    public string? SummaryChangesText => Choices() is { } choices ? InstallMediaSummary.BarChanges(choices, !ListsTheImagesApps) : null;

    /// <summary>
    /// The same parts one by one, each but the last with its comma: the bar sets them side by side, so a line breaks only
    /// between two parts and never inside one ("Apps to install: 2").
    /// </summary>
    public IReadOnlyList<string> SummaryChangeParts =>
        Choices() is { } choices && InstallMediaSummary.BarChangeParts(choices, !ListsTheImagesApps) is { } parts
            ? parts.Select((p, i) => i < parts.Count - 1 ? p + "," : p).ToList()
            : [];

    private void NotifySummary()
    {
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(SummaryChangesText));
        OnPropertyChanged(nameof(SummaryChangeParts));
    }

    /// <summary>The build of the chosen image as the page names it: the download's "26300.9711", or the own ISO's.</summary>
    private string? BuildLabel() =>
        UseDownload ? Download()?.Build : SelectedImage() is { } image ? BuildText(image) : null;

    /// <summary>The start cleanup of earlier builds is still running (a build waits for it).</summary>
    private bool IsCleaning => _cleanup is { IsCompleted: false };

    /// <summary>The page was shown: the free space may have changed since (one drive query), and the own ISO file too (looked at off the window's thread).</summary>
    public void PageShown()
    {
        if (!WasLoaded) return;
        RefreshBuild();
        // Standard uses this PC's profile, which may have changed on another page.
        NotifyPreset();
        // Build and Resume look at the file themselves while they get ready.
        if (!IsPreparing) RefreshIsoFileAsync(fromPage: true).Forget("look at the own ISO");
    }

    private void RefreshBuild()
    {
        OnPropertyChanged(nameof(NeededText));
        OnPropertyChanged(nameof(BuildNote));
        OnPropertyChanged(nameof(BarNote));
        OnPropertyChanged(nameof(CanBuild));
        BuildCommand.NotifyCanExecuteChanged();
        RefreshResume();
    }

    /// <summary>
    /// Another change, a scan or an update started or ended (on any page): Build and Resume follow
    /// <see cref="ChangeGate"/>. The runner checks the gate again, because a click can arrive before the binding updates.
    /// </summary>
    private void OnGateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ChangeGate.CanChange)) return;
        // Without the page shown once there is no bar to update.
        if (!WasLoaded) return;
        NotifySummary();
        RefreshBuild();
    }

    /// <summary>Another change or an update holds the gate: a build would be refused (a scan only delays it, the runner waits for it).</summary>
    private static bool GateBusy => ChangeGate.Instance.Busy || ChangeGate.Instance.Updating;

    public bool CanBuild => !IsPreparing && Problem() is null;

    // The result of the last build, shown on the Build card (and in the window's result bar on another page).
    [ObservableProperty] private string? _resultText;
    [ObservableProperty] private InfoBarSeverity _resultSeverity;
    [ObservableProperty] private string? _resultLogPath;
    [ObservableProperty] private string? _resultIso;

    /// <summary>The last build made an ISO: the page shows the finished card instead of an info bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowResultBar))]
    private bool _hasFinished;

    /// <summary>The last build failed: its info bar keeps the text, and the card offers Show log and Show stage.</summary>
    [ObservableProperty] private bool _hasFailed;

    /// <summary>Upper-case hex SHA-256 of the finished ISO.</summary>
    [ObservableProperty] private string? _resultSha256;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResultSizeText))]
    private long _resultBytes;

    public string ResultSizeText => ByteSize.Format(ResultBytes);

    public bool HasResult => ResultText is not null;

    /// <summary>The info bar shows a failure or a stop; a success has its own card.</summary>
    public bool ShowResultBar => HasResult && !HasFinished;

    // ---- stages of the running build ----

    /// <summary>The stages of the last build (<see cref="MediaBuild.PlannedStages"/>) with their state; empty until the first Build.</summary>
    public ObservableCollection<MediaStageRow> Stages { get; } = [];

    [ObservableProperty] private bool _hasStages;

    /// <summary>"Stage 3 of 8, 12:40" while a build runs.</summary>
    [ObservableProperty] private string? _stagesText;

    /// <summary>The list was filled for a new build: the page scrolls it into view.</summary>
    public event EventHandler? StagesShown;

    /// <summary>
    /// A build failed or was stopped: the page scrolls the Build card with its info bar into view (a user who scrolled up
    /// during the build would see nothing else change).
    /// </summary>
    public event EventHandler? ResultShown;

    private MediaStageRow? _currentStage;
    private bool _stagesRunning;
    private readonly Stopwatch _stageClock = new();

    partial void OnResultTextChanged(string? value)
    {
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(ShowResultBar));
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(AccountProblem));
        OnPropertyChanged(nameof(NeededText));
        NotifySummary();
        OnPropertyChanged(nameof(BuildNote));
        OnPropertyChanged(nameof(BarNote));
        OnPropertyChanged(nameof(CanBuild));
        OnPropertyChanged(nameof(AppsSummary));
        OnPropertyChanged(nameof(AppsSourceText));
        OnPropertyChanged(nameof(SetupSummary));
        OnPropertyChanged(nameof(ProfileSummary));
        NotifyPreset();
        OnPropertyChanged(nameof(CanInstallApps));
        OnPropertyChanged(nameof(InstallAppsSwitch));
        OnPropertyChanged(nameof(InstallNote));
        OnPropertyChanged(nameof(InstallSummary));
        OnPropertyChanged(nameof(OwnChangesSwitch));
        OnPropertyChanged(nameof(OwnChangesSummary));
        OnPropertyChanged(nameof(UnreviewedSwitch));
        OnPropertyChanged(nameof(UnreviewedSourceText));
        OnPropertyChanged(nameof(UnreviewedSummary));
        UpdateCatalogText();
        UpdateIsoText();
        NotifyIsoAdditions();
        UpdateOutputName();
        BuildCommand.NotifyCanExecuteChanged();
        SaveChoicesCommand.NotifyCanExecuteChanged();
        LoadChoicesCommand.NotifyCanExecuteChanged();
        ResetChoicesCommand.NotifyCanExecuteChanged();
        RefreshResume();
    }

    private void RefreshResume()
    {
        OnPropertyChanged(nameof(ResumeText));
        OnPropertyChanged(nameof(ShowResumeBar));
        OnPropertyChanged(nameof(ResumeNoteOnFailureCard));
        OnPropertyChanged(nameof(CanResumeAfterFailure));
        OnPropertyChanged(nameof(SavedBuildText));
        ResumeCommand.NotifyCanExecuteChanged();
        DiscardCommand.NotifyCanExecuteChanged();
    }

    protected override void WorkingChanged() => Changed();

    /// <summary>
    /// The Strings key of the first thing that keeps Build off, or null. Without <paramref name="space"/> the free space is
    /// not compared with a whole build's: a resume needs only what the saved build still has to write, which the engine
    /// checks once it has opened the saved build (MediaBuild's CheckResumeSpace). Never touches the own ISO file: that was
    /// looked at off the window's thread (<see cref="_isoBytes"/>).
    /// </summary>
    private string? Problem(bool space = true)
    {
        if (IsBuilding || IsWorking) return "Media_Building";
        // Another change, an update or a change on another page holds the gate: the runner would refuse the build, after
        // Build had discarded a saved build and filled the stage list.
        if (GateBusy) return "Change_Busy";
        if (!_system.Elevated && !_demo) return "Media_NeedsAdmin";
        if (UseDownload)
        {
            if (_files is null && _savedDownload is null) return "Media_NeedsCatalog";
            if (Download() is null) return "Media_NoImage";
        }
        else
        {
            if (IsoPath is null) return "Media_NeedsIso";
            if (IsReadingIso || IsReadingApps) return "Media_ReadingIso";
            // The read or a later look found no file there, though the page still names it (the demo's sample ISO is no file).
            if (!_demo && _isoBytes is null) return "Media_SourceMissing";
            if (_isoProblem is { } problem) return problem;
            // An install image without a readable image list: the read failed, nothing says the media is wrong.
            if (_isoInfo is { ImageFile: not null, Images.Count: 0 }) return "Media_IsoReadFailed";
            if (_isoInfo is not { ImageFile: not null, HasBootWim: true } info || info.Editions.Count == 0) return "Media_NotWindows11";
        }
        if (Edition is null) return "Media_NoImage";
        if (!UseDownload && SelectedImage() is { } image)
        {
            if (!string.Equals(image.Architecture, CatalogArchitecture, StringComparison.OrdinalIgnoreCase)) return "Media_NotX64";
            if (image.Build is not >= FirstWindows11Build) return "Media_NotWindows11";
        }
        if ((SetupProblem() ?? OutputProblem()) is { } key) return key;
        // While the start cleanup runs, a leftover may hold the space it is about to free; the build waits for the cleanup and
        // checks the space again (MediaBuild.CheckOutputAndSpace) before it writes anything.
        if (space && !IsCleaning && Needed() is { } needed && _system.FreeBytes(OutputPath!) is { } free && free < needed) return "Media_NotEnoughSpace";
        return null;
    }

    /// <summary>What Skip setup still needs: an account name Setup can create, a region and a keyboard.</summary>
    private string? SetupProblem() =>
        !SkipSetup ? null
        : AccountName.Problem(AccountNameText.Trim()) is { } name ? name
        : Region is null || Keyboard is null ? "Media_NeedsRegion"
        : null;

    /// <summary>Why the output path cannot be used, or null.</summary>
    private string? OutputProblem()
    {
        if (OutputPath is not { } output) return "Media_OutputInvalid";
        // A network share, a \\?\ path or a removable drive is refused by its spelling and drive type, before anything
        // asks the share whether the folder exists (the build checks it again).
        if (Path.IsPathFullyQualified(output) && !MediaChoices.IsLocalOutput(output)) return "Media_OutputNotLocal";
        if (!ValidOutput(output)) return "Media_OutputInvalid";
        if (!UseDownload && IsoPath is { } source && SamePath(source, output)) return "Media_OutputInvalid";
        return null;
    }

    private static bool ValidOutput(string path)
    {
        try
        {
            return Path.IsPathFullyQualified(path) && string.Equals(Path.GetExtension(path), ".iso", StringComparison.OrdinalIgnoreCase)
                && Path.GetDirectoryName(path) is { } folder && Directory.Exists(folder) && !Directory.Exists(path);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool SamePath(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>The catalog file for the chosen language and edition; while a saved build resumes, the one it was made from.</summary>
    private EsdFile? Download() =>
        _savedDownload is { } saved ? saved
        : _files is { } files && Language is { } language && Edition is { } edition
            ? MediaCatalog.Pick(files, language.Key, CatalogArchitecture, edition.Key)
            : null;

    /// <summary>The image of the own ISO the edition list points to (its key is the image index).</summary>
    private WimImageInfo? SelectedImage() =>
        _isoInfo is { } info && Edition is { } edition ? info.Editions.FirstOrDefault(i => i.Index.ToString(CultureInfo.InvariantCulture) == edition.Key) : null;

    private MediaSource? Source() =>
        UseDownload ? Download() is { } esd ? new MediaSource(esd, null) : null
        : IsoPath is { } iso ? new MediaSource(null, iso) : null;

    private long? Needed()
    {
        if (Source() is not { } source) return null;
        var compression = SmallerIso ? MediaCompression.Recovery : MediaCompression.Wim;
        if (source.Download is { } esd) return MediaBuild.NeededBytes(source, esd.Size, compression);
        // The length the read found, never the file itself (this runs on every refresh).
        return _isoBytes is { } length ? MediaBuild.NeededBytes(source, length, compression) : null;
    }

    /// <summary>
    /// The request from the page's choices (the mapping --build-media shares, <see cref="MediaChoices.ToRequest"/>); null
    /// when they do not make one (Build is off then).
    /// </summary>
    private MediaRequest? Request() => Problem() is null ? Choices()?.ToRequest() : null;

    /// <summary>The page's choices as they stand, whether or not Build is on; null without a source and an edition.</summary>
    private MediaChoices? Choices()
    {
        if (Source() is not { } source || Edition is null) return null;
        // The page's list may lack the edition of a saved build by now: its own file names it.
        var edition = _savedDownload?.Edition ?? Edition.Key;
        var image = UseDownload ? null : SelectedImage();
        var tunero = ApplyProfile && CanApplyProfile && _system.ExePath is { } exe
            ? new TuneroCopy(exe, Profile?.Key ?? _system.ProfileId(), _system.Theme())
            : null;
        return new MediaChoices(source, image is not null ? image.Edition ?? image.Name : edition, image?.Index,
            image?.DefaultLanguage ?? image?.Languages.FirstOrDefault(), Lang,
            RemoveApps ? AppRows.Where(r => r.IsChecked).Select(r => r.Entry.Name).ToList() : [],
            SkipSetup, AccountNameText, Region?.Key, Keyboard?.Key, AllowUnsupported, tunero, OutputPath!)
        {
            RemoveUnreviewed = RemoveUnreviewed && !UseDownload ? UnreviewedRows.Where(r => r.IsChecked).Select(r => r.Key).ToList() : [],
            InstallApps = InstallApps && tunero is not null ? InstallRows.Where(r => r.IsChecked).Select(r => r.Key).ToList() : [],
            ApplyChanges = ApplyOwnChanges && tunero is not null ? OwnChangeIds() : [],
            Compression = SmallerIso ? MediaCompression.Recovery : MediaCompression.Wim,
            Settings = new MediaImageSettings(NoReservedStorage, AllowUnsupported && AllowUnsupportedUpgrades),
            KeepIsoScripts = KeepIsoScripts && !UseDownload,
        };
    }

    /// <summary>The question before the build (what goes into the ISO); null when the choices do not make a request. Also rendered by --media-demo review.</summary>
    internal ConfirmRequest? ReviewRequest() =>
        Problem() is null && Choices() is { } choices ? InstallMediaSummary.Review(choices, Edition!.Text, BuildLabel(), Keyboard?.Text, ReplacesUnasked(), UseDownload ? [] : _isoInfo?.Additions) : null;

    /// <summary>The output file exists and the save dialog did not ask about it: a loaded or saved choices file named it.</summary>
    private bool ReplacesUnasked() =>
        OutputPath is { } output && output != _confirmedOutput && MediaChoices.IsLocalOutput(output) && _system.FileExists(output);

    /// <summary>
    /// Builds from the beginning. A saved build is discarded first, after the review and one more question: a new build
    /// starts in a new work folder, and the saved one would keep its gigabytes on the drive (Resume goes on from it
    /// instead). Cancelling either keeps the saved build.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanBuild))]
    private async Task BuildAsync()
    {
        if (!CanHold) return;
        IsPreparing = true;
        try
        {
            // The own ISO may be gone or replaced since it was read: Build then says so (off the window's thread, as every
            // look at it). The note says that Build checks meanwhile, and the choices stay as the review will show them. A
            // file that was replaced is read again first, as Resume waits for it, so the review shows the new image.
            await RefreshIsoFileAsync();
            await IsoLoading;
            await AppsLoading;
            if (Request() is not { } request || ReviewRequest() is not { } review) return;
            // The review shows every choice once more; cancelling it builds nothing.
            if (_dialogs.ConfirmApply(review) is null) return;
            Func<Task<bool>>? discard = null;
            if (Resumable is { } saved)
            {
                if (!_dialogs.Ask(Loc.Instance["Media_DiscardTitle"], Loc.Instance.Format("Media_DiscardFirstText", ByteSize.Format(saved.Bytes), DriveOf(saved)),
                        Loc.Instance["Media_DiscardAndBuild"]))
                    return;
                // Only once the build may run: a build that another change keeps from starting keeps the saved build.
                discard = () => DiscardSavedAsync(saved);
            }
            await (_running = RunBuildAsync(request, Choices(), before: discard));
        }
        finally
        {
            IsPreparing = false;
        }
    }

    /// <summary>
    /// Runs the build, or with <paramref name="resume"/> goes on with a saved build from <paramref name="resumesAt"/> (the
    /// stages before it show as done from the saved build). <paramref name="remember"/> are the choices it started with,
    /// kept for the next visit when it succeeds. <paramref name="before"/> runs first, once no other change runs (false:
    /// nothing is built). Afterwards the page looks for a saved build again: one the failure left. When another change, a
    /// scan, an update or another Tunero keeps the build from starting, the page stays as it was (the runner says why).
    /// </summary>
    private async Task RunBuildAsync(MediaRequest request, MediaChoices? remember = null,
        Func<IProgress<MediaProgress>, CancellationToken, Task<MediaBuildResult>>? resume = null, MediaStage? resumesAt = null,
        Func<Task<bool>>? before = null)
    {
        using var stop = new CancellationTokenSource();
        MediaBuildResult? result = null;
        Exception? failure = null;
        var stopped = false;
        var started = false;
        var stopLeft = MediaLeftover.Unknown;
        try
        {
            await RunWorkAsync("install media", Loc.Instance["Media_Building"], async scope =>
            {
                if (before is not null && !await before()) return;
                started = true;
                _stop = stop;
                ChoicesNote = null;
                _droppedNames = [];
                IsBuilding = true;
                ResultText = null;
                ResultLogPath = null;
                ResultIso = null;
                ResultSha256 = null;
                HasFinished = false;
                HasFailed = false;
                _buildLeft = MediaLeftover.Unknown;
                ResumeNote = null;
                StartStages(MediaBuild.PlannedStages(request), resumesAt);
                // The banner: "4 of 8" as the stage list counts (the stages a resume took from the saved build count as
                // done), the stage with its percentage, and the time the build has taken so far (refreshed every second).
                var clock = Stopwatch.StartNew();
                (double? Percent, string Stage) last = (null, Loc.Instance["Media_Building"]);
                var counted = -1;
                void Show()
                {
                    if (_currentStage is { } row && Stages.IndexOf(row) is var index and >= 0 && index != counted)
                    {
                        counted = index;
                        scope.Step(index, Stages.Count, null);
                    }
                    // The bar shows the stage's own percentage; the count keeps the place in the build.
                    scope.Report(last.Percent, Loc.Instance.Format("Media_Progress", last.Stage, Elapsed(clock.Elapsed)));
                    ShowStageClock(clock.Elapsed);
                }
                var progress = new WindowProgress(reported =>
                {
                    var p = WithAppName(reported);
                    ApplyProgress(p);
                    last = (p.Percent, StageText(p));
                    Show();
                });
                using var ticking = new CancellationTokenSource();
                var ticker = TickAsync(Show, ticking.Token);
                try
                {
                    // A cleanup of earlier builds finishes first: the two never run together. It can wait minutes for a DISM
                    // that a killed build left running, so the banner says it cleans up; Stop ends the build here and the
                    // cleanup goes on by itself.
                    if (_cleanup is { IsCompleted: false } cleanup)
                    {
                        last = (null, Loc.Instance["Media_Stage_Cleanup"]);
                        Show();
                        await cleanup.WaitAsync(stop.Token);
                        last = (null, Loc.Instance["Media_Building"]);
                        clock.Restart();
                    }
                    result = await (resume is not null ? resume(progress, stop.Token) : _build(request, progress, stop.Token));
                }
                catch (OperationCanceledException ex) when (stop.IsCancellationRequested)
                {
                    stopped = true;
                    if (ex is MediaBuildStoppedException { Left: var left }) stopLeft = left;
                }
                catch (Exception ex) when (ex is MediaBuildException or ArgumentException or IOException or UnauthorizedAccessException)
                {
                    failure = ex;
                }
                finally
                {
                    ticking.Cancel();
                    await ticker;
                }
            }, stop, duration: Durations.HalfHour);
        }
        finally
        {
            _stop = null;
            IsBuilding = false;
        }

        if (!started) return;
        FinishStages(result is not null, stopped, failure);
        if (result is not null)
        {
            ShowSuccess(result);
            if (remember is not null && !_demo) Remember(remember);
            ReleaseOutputName(result.Iso);
        }
        else if (failure is not null) ShowFailure(failure);
        else if (stopped)
        {
            _buildLeft = stopLeft;
            OnPropertyChanged(nameof(SavedBuildText));
            Show(Loc.Instance["Media_Stopped"], InfoBarSeverity.Informational);
        }
        // A failure or a stop is said on the Build card at the page's end: it scrolls into view (a success has its own card there).
        if (result is null && (failure is not null || stopped)) ResultShown?.Invoke(this, EventArgs.Empty);
        await RefreshResumableAsync();
    }

    /// <summary>
    /// The picked or loaded name was for this build alone: the next one gets a free name that follows the choices, beside the
    /// finished ISO, which it would replace otherwise.
    /// </summary>
    private void ReleaseOutputName(string iso)
    {
        _confirmedOutput = null;
        _outputPicked = false;
        _outputFolder = Path.GetDirectoryName(iso);
        Changed();
    }

    /// <summary>The engine reports a removed app by its package name: the page shows its name, where the reviewed list has one.</summary>
    private MediaProgress WithAppName(MediaProgress p) =>
        p.Stage == MediaStage.Apps && p.Detail is { } package && CatalogData.Current.Appx.Apps.FirstOrDefault(a => a.Matches(package)) is { } app
            ? p with { Detail = app.Label(Lang) }
            : p;

    /// <summary>
    /// <see cref="Progress{T}"/> for the window: reports reach the handler on the window's thread, in the order they were
    /// made. Without a window (a test) the handler runs where the report is made, so nothing depends on a thread pool.
    /// </summary>
    private sealed class WindowProgress(Action<MediaProgress> handler) : IProgress<MediaProgress>
    {
        private readonly SynchronizationContext? _window = SynchronizationContext.Current is System.Windows.Threading.DispatcherSynchronizationContext ? SynchronizationContext.Current : null;

        public void Report(MediaProgress value)
        {
            if (_window is { } window) window.Post(_ => handler(value), null);
            else handler(value);
        }
    }

    /// <summary>The list for a new run; with <paramref name="resumesAt"/> the stages before it are done, from the saved build (no time: this run did not take any).</summary>
    private void StartStages(IReadOnlyList<MediaStage> stages, MediaStage? resumesAt = null)
    {
        _demoStages = null;
        Stages.Clear();
        foreach (var stage in stages)
            Stages.Add(stage < resumesAt
                ? new MediaStageRow(stage) { State = MediaStageState.Done, FromSavedBuild = true }
                : new MediaStageRow(stage));
        HasStages = true;
        StagesText = null;
        _currentStage = null;
        _stagesRunning = true;
        StagesShown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A stage begins (the one before is done) or reports its percent and what it is working on.</summary>
    private void ApplyProgress(MediaProgress p)
    {
        if (!_stagesRunning) return;
        // Cleanup is no row: the engine reports it after a success but also before it rethrows a failure or Stop, so
        // FinishStages, which knows how the build ended, closes the running row.
        if (p.Stage == MediaStage.Cleanup) return;
        var index = Stages.ToList().FindIndex(s => s.Stage == p.Stage);
        if (index < 0) return;
        var row = Stages[index];
        if (_currentStage != row)
        {
            if (_currentStage is not null && Stages.IndexOf(_currentStage) > index) return;
            CloseCurrent(MediaStageState.Done);
            foreach (var earlier in Stages.Take(index).Where(s => s.State == MediaStageState.Waiting)) earlier.State = MediaStageState.Done;
            _currentStage = row;
            _stageClock.Restart();
            row.State = MediaStageState.Running;
        }
        if (p.Percent is null && p.Detail is null)
        {
            row.Detail = null;
        }
        else if (p.Detail is not null)
        {
            row.Detail = p.Detail;
        }
        row.Percent = p.Percent;
    }

    private void CloseCurrent(MediaStageState state)
    {
        if (_currentStage is not { } row) return;
        _currentStage = null;
        row.Duration = _stageClock.Elapsed;
        row.Percent = null;
        if (state == MediaStageState.Done) row.Detail = null;
        row.State = state;
    }

    /// <summary>Once a second: the running stage's time and "Stage 3 of 8, 12:40".</summary>
    private void ShowStageClock(TimeSpan elapsed)
    {
        if (!_stagesRunning || _currentStage is not { } row) return;
        row.Duration = _stageClock.Elapsed;
        StagesText = Loc.Instance.Format("Media_StagesCount", Stages.IndexOf(row) + 1, Stages.Count, Elapsed(elapsed));
    }

    /// <summary>The build ended: the running stage is done, stopped or failed (with the reason), the stages after it did not run.</summary>
    private void FinishStages(bool succeeded, bool stopped, Exception? failure)
    {
        _stagesRunning = false;
        StagesText = null;
        if (succeeded) CloseCurrent(MediaStageState.Done);
        else if (stopped) CloseCurrent(MediaStageState.Stopped);
        else if (failure is not null)
        {
            var row = _currentStage ?? (failure is MediaBuildException m ? Stages.FirstOrDefault(s => s.Stage == m.Stage) : null);
            if (row is not null)
            {
                var detail = FailureDetail(failure);
                if (row == _currentStage) CloseCurrent(MediaStageState.Failed);
                row.State = MediaStageState.Failed;
                row.Detail = detail;
            }
        }
        foreach (var row in Stages.Where(s => s.State == MediaStageState.Waiting)) row.State = MediaStageState.NotRun;
    }

    /// <summary>The reason in words with DISM's or Windows' error code, as the result line says it (without the stage).</summary>
    private static string FailureDetail(Exception ex)
    {
        if (ex is not MediaBuildException m) return Loc.Instance.Format("Media_FailedRequest", ex.Message);
        var text = Reason(m);
        return m.Code is { } code ? text + " " + Loc.Instance.Format("Media_ErrorCode", CodeText(code)) : text;
    }

    private static string Reason(MediaBuildException m) =>
        m.Key is { } key ? Loc.Instance[key] : m.InUse ? Loc.Instance["Media_IsoInUse"] : Loc.Instance["Media_FailedUnknown"];

    private static async Task TickAsync(Action show, CancellationToken ct)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
                show();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>"12:05" or "1:02:05".</summary>
    private static string Elapsed(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);

    private static string StageText(MediaProgress p)
    {
        var stage = Loc.Instance[$"Media_Stage_{p.Stage}"];
        return p.Detail is { Length: > 0 } detail ? $"{stage}: {detail}" : stage;
    }

    private void ShowSuccess(MediaBuildResult result, bool window = true)
    {
        ResultIso = result.Iso;
        ResultLogPath = result.LogPath;
        ResultBytes = result.Bytes;
        ResultSha256 = result.Sha256;
        HasFinished = true;
        // The page shows the finished card; the text is for the window's result bar when the build ends on another page.
        Show(Loc.Instance.Format("Media_Done", result.Iso, ByteSize.Format(result.Bytes)), InfoBarSeverity.Success, window);
    }

    /// <summary>The stage, the reason in words, DISM's or Windows' error code, and where the log is.</summary>
    private void ShowFailure(Exception ex, bool window = true)
    {
        Log.Warn("media", $"build failed: {ex.Message}");
        _buildLeft = (ex as MediaBuildException)?.Left ?? MediaLeftover.Unknown;
        HasFailed = true;
        OnPropertyChanged(nameof(SavedBuildText));
        if (ex is not MediaBuildException m)
        {
            Show(Loc.Instance.Format("Media_FailedRequest", ex.Message), InfoBarSeverity.Error, window);
            return;
        }
        var text = Loc.Instance.Format("Media_Failed", Loc.Instance[$"Media_Stage_{m.Stage}"], Reason(m));
        if (m.Code is { } code) text += " " + Loc.Instance.Format("Media_ErrorCode", CodeText(code));
        if (m.LogPath is { } log) text += " " + Loc.Instance.Format("Media_LogAt", log);
        ResultLogPath = m.LogPath;
        Show(text, InfoBarSeverity.Error, window);
    }

    /// <summary>DISM's HRESULTs as 0x800F081F, Windows' small error numbers as they are (87).</summary>
    private static string CodeText(int code) =>
        code is < 0 or > 0xFFFF ? $"0x{code:X8}" : code.ToString(CultureInfo.InvariantCulture);

    private void Show(string text, InfoBarSeverity severity, bool window = true)
    {
        ResultText = text;
        ResultSeverity = severity;
        // The page shows it on the Build card; on another page (a build goes on there) the window's result bar says it.
        if (window && Owner.CurrentPage != Page.InstallMedia) Owner.ShowResult(text, severity);
    }
}
