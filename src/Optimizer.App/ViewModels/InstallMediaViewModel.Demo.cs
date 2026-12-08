using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Catalog;
using Optimizer.Core.Debloat;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Media;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public sealed partial class InstallMediaViewModel
{
    // ---- demo (--media-demo) ----

    /// <summary>
    /// The stage list of a finished sample build: all done, or stopped by <paramref name="failure"/> (the stages after it did
    /// not run). With <paramref name="resumesAt"/> a resume: the stages before it are done, from the saved build. The stages
    /// are the ones the page's choices plan (<see cref="MediaBuild.PlannedStages"/>); before the page has loaded there are no
    /// choices yet, so <see cref="LoadAsync"/> builds the list again.
    /// </summary>
    private void DemoStages(MediaBuildException? failure, MediaStage? resumesAt = null)
    {
        _demoStages = (failure, resumesAt);
        IReadOnlyList<MediaStage> stages = Choices()?.ToRequest() is { } request
            ? MediaBuild.PlannedStages(request)
            : [MediaStage.Download, MediaStage.Check, MediaStage.Unpack, MediaStage.Apps, MediaStage.Shrink, MediaStage.Files, MediaStage.Iso, MediaStage.Verify];
        Stages.Clear();
        var failed = false;
        foreach (var (stage, i) in stages.Select((s, i) => (s, i)))
        {
            var minutes = InstallMediaDemo.Minutes.GetValueOrDefault(stage, 1);
            var row = new MediaStageRow(stage) { FromSavedBuild = stage < resumesAt };
            if (stage < resumesAt)
            {
                row.State = MediaStageState.Done;
            }
            else if (failed) row.State = MediaStageState.NotRun;
            else if (failure is not null && failure.Stage == stage)
            {
                row.State = MediaStageState.Failed;
                row.Detail = FailureDetail(failure);
                row.Duration = TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(7);
                failed = true;
            }
            else
            {
                row.State = MediaStageState.Done;
                row.Duration = TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(7 * (i + 1));
            }
            Stages.Add(row);
        }
        HasStages = true;
    }

    /// <summary>
    /// Developer aid: the sample catalog instead of Microsoft's, a sample own ISO, and a build that only shows its stages,
    /// then a sample failure and the next time a sample success. Nothing goes to the network, attaches or runs.
    /// <paramref name="show"/>, comma-separated: "fail" or "done" shows that result at once, "expand" unfolds the change
    /// cards, "progress" starts a build that stays in the middle of Apps (the stage list mid-build), "review" turns on the Expert option that warns in the review (and the Windows parts card with four parts), "parts" turns on the Windows parts card with four parts ticked, "iso" chooses the sample own ISO, "umlaut" types an account name Setup cannot create, "cleanup" shows the Build card while the start cleanup
    /// runs, "dropped" shows the note about remembered choices that no longer fit, "smaller" chooses Smaller ISO (for screenshots),
    /// "resume" offers a sample saved build (the info bar with Resume and Discard; Resume runs the stages from Files on),
    /// "resumefail" shows a failure in the ISO stage that left the saved build (the failure card with Resume), "resumed" the
    /// stage list of a finished resume.
    /// </summary>
    public void UseDemo(string? show)
    {
        var shows = (show ?? "").Split(',', StringSplitOptions.TrimEntries);
        ExpandOptions = shows.Contains("expand");
        if (ExpandOptions)
        {
            // The install card with two apps ticked, as a filled-in example (the lists are built when the page loads).
            InstallApps = true;
            _installTicks.UnionWith(["Valve.Steam", "Mozilla.Firefox"]);
        }
        // "review": the choices a review has something to warn about (the review itself is shown by --confirm-shot).
        AllowUnsupported = shows.Contains("review") || shows.Contains("upgrades");
        AllowUnsupportedUpgrades = shows.Contains("review") || shows.Contains("upgrades");
        PreventDeviceEncryption = shows.Contains("review");
        NoReservedStorage = shows.Contains("review");
        // "parts": the optional Windows parts card on, with four ticked as an example (the rows are built when the page loads).
        RemoveParts = shows.Contains("review") || shows.Contains("parts");
        if (RemoveParts) _partTicks.UnionWith(["wordpad", "stepsRecorder", "speech", "recall"]);
        SmallerIso = shows.Contains("smaller");
        _demo = true;
        _catalog = new InstallMediaDemo.Catalog();
        _demoProgress = shows.Contains("progress");
        var demo = new InstallMediaDemo.Build { Freeze = _demoProgress };
        _build = demo.RunAsync;
        // "resume", "resumefail": a sample saved build that Discard or a resume removes; Resume applies the page's own choices.
        var saved = shows.Contains("resume") || shows.Contains("resumefail") ? InstallMediaDemo.Saved() : null;
        _system = _system with
        {
            Elevated = true, ExePath = _system.ExePath ?? "Tunero.exe", IsPublishedExe = true,
            ReadIso = (_, _) => Task.FromResult(InstallMediaDemo.Iso()),
            ReadIsoApps = (_, _, _) => Task.FromResult(InstallMediaDemo.IsoApps()),
            FindResumable = () => saved is not null ? [saved] : [],
            DiscardBuild = _ => saved = null,
            ResumeBuild = (folder, request, progress, ct) =>
            {
                saved = null;
                return demo.ResumeAsync(folder, request, progress, ct);
            },
            SavedChoices = _ => Choices() is { } choices ? MediaRequestFile.FromChoices(choices, choices.Tunero?.Profile, choices.Tunero?.Theme).ToJson() : null,
        };
        CanApplyProfile = true;
        ApplyProfile = true;
        AccountNameText = shows.Contains("umlaut") ? "Jürgen" : "Anna";
        if (shows.Contains("iso"))
        {
            UseDownload = false;
            IsoPath = Path.Combine(Path.GetTempPath(), "Win11_26H2_German_x64.iso");
        }
        // "dropped": the note that names remembered values that no longer fit (for screenshots).
        if (shows.Contains("dropped"))
            ShowDropped(new MediaDroppedValue[] { new("source"), new("profile"), new("installApps", "Contoso.NotAnApp") }.Select(DroppedText));
        if (shows.Contains("cleanup")) _cleanup = new TaskCompletionSource().Task;   // never ends: the card shows the running cleanup
        if (shows.Contains("fail"))
        {
            ShowFailure(InstallMediaDemo.Failure(), window: false);
            DemoStages(InstallMediaDemo.Failure());
        }
        else if (shows.Contains("resumefail"))
        {
            ShowFailure(InstallMediaDemo.IsoFailure(), window: false);
            DemoStages(InstallMediaDemo.IsoFailure());
        }
        else if (shows.Contains("resumed"))
        {
            DemoStages(null, MediaStage.Files);
            ShowSuccess(InstallMediaDemo.Result(Path.Combine(Path.GetTempPath(), "Windows11_Tunero.iso")), window: false);
        }
        else if (shows.Contains("done"))
        {
            DemoStages(null);
            ShowSuccess(InstallMediaDemo.Result(Path.Combine(Path.GetTempPath(), "Windows11_Tunero.iso")), window: false);
        }
    }
}
