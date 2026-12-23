using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Logging;
using Optimizer.Core.Media;
using Optimizer.Core.Platform;

namespace Optimizer.App.ViewModels;

public sealed partial class InstallMediaViewModel
{
    // ---- stop, close and leftovers ----

    /// <summary>Stops a running build and waits until it has cleaned up (closing the window asks for this).</summary>
    public async Task StopAndWaitAsync()
    {
        _stop?.Cancel();
        if (_running is { } running) await running;
    }

    /// <summary>
    /// Removes what killed or crashed builds left (work folders at drive roots, their mounted images), in the background.
    /// Only when no build runs; a build that starts meanwhile waits for it. Never throws.
    /// </summary>
    public Task CleanLeftoversAsync()
    {
        if (IsBuilding || _cleanLeftovers is null) return Task.CompletedTask;
        var cleanup = _cleanup = Clean(_cleanLeftovers);
        RefreshBuild();
        return Finish(cleanup);

        // Resumes on the window's thread (called from there): the free space and the note are read again.
        async Task Finish(Task cleanup)
        {
            await cleanup;
            RefreshBuild();
            // The cleanup discarded the mounts of saved builds: one may be offered now.
            if (!IsBuilding) await RefreshResumableAsync();
        }

        static async Task Clean(Func<CancellationToken, Task> clean)
        {
            try
            {
                await clean(CancellationToken.None);
            }
            catch (Exception ex)
            {
                Log.Error("media", "cleanup of earlier builds failed", ex);
            }
        }
    }

    // ---- a saved build: Resume and Discard ----

    /// <summary>
    /// The newest saved build (<see cref="MediaBuild.FindResumable"/>): a build that failed or was stopped after the download
    /// or once the Windows image was finished. The page offers Resume (with the same choices) or Discard.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResumeText), nameof(ShowResumeBar), nameof(CanResumeAfterFailure), nameof(SavedBuildText))]
    [NotifyCanExecuteChangedFor(nameof(ResumeCommand), nameof(DiscardCommand))]
    private ResumableBuild? _resumable;

    /// <summary>Why Resume did not start (a missing catalog, choices that no longer fit), or why Discard failed; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResumeNoteOnFailureCard))]
    private string? _resumeNote;

    /// <summary>The note shows on the failure card when Resume and Discard are there (else under the info bar's buttons).</summary>
    public bool ResumeNoteOnFailureCard => HasFailed && ResumeNote is not null;

    /// <summary>"A build stopped after the download. ... The saved build takes 9.9 GB on drive C:."</summary>
    public string? ResumeText => Resumable is { } saved
        ? Loc.Instance.Format(saved.Checkpoint.Kind == CheckpointKind.Downloaded ? "Media_ResumeDownloaded" : "Media_ResumeImageReady", ByteSize.Format(saved.Bytes), DriveOf(saved))
        : null;

    /// <summary>The info bar with Resume and Discard while no build runs; after a failure the failure card offers them.</summary>
    public bool ShowResumeBar => Resumable is not null && !IsBuilding && !HasFailed;

    /// <summary>The failed build left a saved build: the failure card offers Resume too.</summary>
    public bool CanResumeAfterFailure => HasFailed && Resumable is not null && !IsBuilding;

    /// <summary>What the last build left behind when it failed (<see cref="ShowFailure"/>) or was stopped; Unknown when it did not say.</summary>
    private MediaLeftover _buildLeft;

    /// <summary>
    /// On the Build card, what a failed build left on the drive: the saved build Resume goes on from (and how much it
    /// takes on which drive, until Resume or Discard), or that its work files are gone and Build ISO starts over. After a
    /// Stop only what nothing else on the page shows: files or a mounted image that stay until the next start.
    /// </summary>
    public string? SavedBuildText =>
        CanResumeAfterFailure && Resumable is { } saved
            ? Loc.Instance.Format(saved.Checkpoint.Kind == CheckpointKind.Downloaded ? "Media_FailedKeptDownload" : "Media_FailedKeptImage",
                ByteSize.Format(saved.Bytes), DriveOf(saved))
            : _buildLeft switch
            {
                MediaLeftover.Deleted when HasFailed => Loc.Instance[UseDownload ? "Media_FailedNothingKeptDownload" : "Media_FailedNothingKept"],
                MediaLeftover.SavedBuildMounted => Loc.Instance["Media_FailedKeptMounted"],
                MediaLeftover.UntilNextStart => Loc.Instance["Media_FailedWorkFilesStay"],
                _ => null,
            };

    private bool CanResumeOrDiscard => Resumable is not null && CanHold && !IsWorking && !IsCleaning;

    /// <summary>Resume runs a build: not while another change or an update holds the gate (Discard only deletes the saved files).</summary>
    private bool CanResume => CanResumeOrDiscard && !GateBusy;

    partial void OnHasFailedChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowFailedBar));
        RefreshResume();
    }

    /// <summary>The drive letter of the saved build ("C"): the text says "on drive C", where "C:." would read oddly at a sentence end.</summary>
    private static string DriveOf(ResumableBuild saved) => Path.GetPathRoot(saved.WorkFolder)?.TrimEnd('\\', ':') ?? saved.WorkFolder;

    /// <summary>Looks for saved builds again off the window's thread (administrator rights needed: the folders are locked to Administrators).</summary>
    private async Task RefreshResumableAsync()
    {
        var system = _system;
        if (!system.Elevated) return;
        try
        {
            Resumable = (await Task.Run(() => system.FindResumable())).FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("media", "saved builds could not be listed: " + ex.Message);
        }
    }

    /// <summary>
    /// Resume needs the same choices: the saved build's choices.json is applied to the page (as a remembered file is, every
    /// value that no longer fits named), and the build goes on from its checkpoint with the request the page then makes. The
    /// engine refuses a request or saved files that do not match (Media_ResumeInvalid). An own ISO is read first, as for
    /// Build; a download needs no catalog when the saved build names its file (<see cref="ResumableBuild.Download"/>).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanResume))]
    private async Task ResumeAsync()
    {
        if (Resumable is not { } saved || !CanHold) return;
        // Until the build runs, the choices stay as the saved ones make them and Build, Load choices and Discard stay off:
        // a change in between would make another request, which the engine refuses after the stage list was shown.
        IsPreparing = true;
        try
        {
            ResumeNote = null;
            MediaRequestFile? file = null;
            try
            {
                // Off the window's thread: the parse looks for an own ISO, which may lie on a share that went away.
                var keyboards = _keyboardProfiles;
                if (_system.SavedChoices(saved.WorkFolder) is { } text) file = await Task.Run(() => MediaRequestFile.ParseKeepingWhatFits(text, keyboards));
            }
            catch (MediaRequestFileException ex)
            {
                Log.Warn("media", $"the saved build's choices were not used: {ex.Message}");
            }
            if (file is null)
            {
                ResumeNote = Loc.Instance["Media_ResumeInvalid"];
                return;
            }
            _droppedNames = [];
            _savedDownload = file.IsDownload ? saved.Download : null;
            ShowDropped(ApplyChoices(file));
            // A read that runs (a new ISO the choices name) looks at the file itself; the same ISO is not read again but
            // looked at once more (off the window's thread), as before Build.
            var reading = !IsoLoading.IsCompleted;
            await IsoLoading;
            await AppsLoading;
            if (!reading)
            {
                await RefreshIsoFileAsync();
                await IsoLoading;
                await AppsLoading;
            }
            // A value that no longer fits (named in the choices note) makes another request: the engine would refuse it.
            if (_droppedNames.Count > 0)
            {
                ResumeNote = Loc.Instance["Media_ResumeInvalid"];
                return;
            }
            var problem = Problem(space: false);
            if (problem is not null || Choices()?.ToRequest() is not { } request)
            {
                ResumeNote = Loc.Instance[problem ?? "Media_ResumeInvalid"];
                return;
            }
            var folder = saved.WorkFolder;
            await (_running = RunBuildAsync(request, Choices(), (progress, ct) => _system.ResumeBuild(folder, request, progress, ct), saved.Checkpoint.ResumesAt));
        }
        finally
        {
            if (_savedDownload is not null)
            {
                // The page's own download again: the list follows what that image holds.
                _savedDownload = null;
                UpdateImageApps();
            }
            IsPreparing = false;
        }
    }

    /// <summary>Deletes the saved build after asking (it frees its gigabytes; a later build starts from the beginning). Resume and Build wait until it is gone.</summary>
    [RelayCommand(CanExecute = nameof(CanResumeOrDiscard))]
    private async Task DiscardAsync()
    {
        if (Resumable is not { } saved || !CanHold) return;
        if (!_dialogs.Ask(Loc.Instance["Media_DiscardTitle"], Loc.Instance.Format("Media_DiscardText", ByteSize.Format(saved.Bytes), DriveOf(saved)), Loc.Instance["Media_DiscardButton"]))
            return;
        IsPreparing = true;
        try
        {
            await DiscardSavedAsync(saved);
        }
        finally
        {
            IsPreparing = false;
        }
    }

    /// <summary>Deletes the saved build off the window's thread (gigabytes); false, with the note, when that failed.</summary>
    private async Task<bool> DiscardSavedAsync(ResumableBuild saved)
    {
        ResumeNote = null;
        var system = _system;
        try
        {
            await Task.Run(() => system.DiscardBuild(saved.WorkFolder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Warn("media", $"the saved build in {saved.WorkFolder} could not be discarded: {ex.Message}");
            ResumeNote = Loc.Instance["Media_DiscardFailed"];
            return false;
        }
        Resumable = null;
        await RefreshResumableAsync();
        return true;
    }
}
