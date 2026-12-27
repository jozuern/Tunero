using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// Installing this copy (<see cref="InstallService"/>, <see cref="AppInstall"/>): into Program Files, with the Start menu entry.
/// Offered by the card on the Overview (MainViewModel.FirstStart) and by the screen Settings opens over the window.
/// </summary>
public sealed partial class MainViewModel
{
    private InstallService? _installs;

    /// <summary>The setup screen covers the window.</summary>
    [ObservableProperty] private bool _setupShown;

    [ObservableProperty] private bool _setupStartMenu = true;

    /// <summary>Settings offers the install: this copy could be installed (signed, downloaded, not installed).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReapplyHint))]
    private bool _canInstall;

    /// <summary>Install runs (the copy and its checks take a few seconds): the buttons wait.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SetupInstallCommand), nameof(SetupRunHereCommand))]
    private bool _setupBusy;

    private bool SetupIdle => !SetupBusy;

    /// <summary>
    /// Why Install did not go ahead, shown with the buttons until it can (<see cref="OnGateChanged"/>): the window's result bar
    /// is drawn under the screen of Settings, so a note there would be hidden while it stays open for a second try.
    /// </summary>
    [ObservableProperty] private string? _setupNote;

    partial void OnSetupShownChanged(bool value) => SetupNote = null;

    /// <summary>The folder the exe runs from now, for the screen's text.</summary>
    public string SetupFolder => Path.GetDirectoryName(Install.ExePath) ?? "";

    public string SetupProgramFilesHint => Loc.Instance.Format(_setupPortable ? "Setup_ProgramFilesHintStick" : "Setup_ProgramFilesHint", SetupFolder);

    /// <summary>This process runs the copy the setup installed into Program Files.</summary>
    private static bool RunsInstalled(string? exe) => SetupChecks.IsInstalledCopy(exe, SetupChecks.DefaultInstalledExe);

    /// <summary>What the uninstall removes besides the exe when this is the installed copy.</summary>
    private static UninstallService.InstalledCopy? InstalledCopyOf(string? exe, IRegistryRoots machine) =>
        RunsInstalled(exe) ? new UninstallService.InstalledCopy(AppInstall.DefaultFolder, () => AppInstall.RemoveEntry(machine)) : null;

    private InstallService Installs => _installs ??= new InstallService(Install.ExePath ?? "", _settings, _settings.Save, this,
        _system.InstallSteps(() => StartMenuFolder), _system.Launch);

    /// <summary>
    /// At start, with the first results: the card for a signed copy run from where it was downloaded, else the Start menu
    /// question (<see cref="SetupDecision"/>).
    /// </summary>
    public async Task OfferSetupAsync(bool plainStart)
    {
        SetupChoice choice;
        try
        {
            choice = await _setup.DecideAsync(plainStart);
        }
        finally
        {
            _offerPending = false;
        }
        if (choice.CanInstall is { } canInstall) (CanInstall, _installChecked) = (canInstall, true);
        _setupPortable = choice.Portable;
        NotifySetupTexts();
        InstallOffered = choice.Offer == SetupOffer.InstallCard;
        // The note for a first start waited for this.
        BuildBanners();
        if (choice.Offer != SetupOffer.StartMenuQuestion) return;
        // One question at a time: a first start asks what this PC is for before anything else.
        await _goalAnswered.Task;
        OfferStartMenuEntry();
    }

    /// <summary>
    /// The installed copy's first start (--installed-from): deletes the downloaded exe when it is still the same file (and
    /// the setup folder of a first sign-in it came from), and moves a Start menu entry that still starts the downloaded exe
    /// to the installed one. A copy on a stick or a share stays as it is. <paramref name="report"/> false: the result goes to the log only (the first sign-in shows its own).
    /// </summary>
    public async Task FinishInstallAsync(string oldExe, bool report = true)
    {
        if (Install.ExePath is not { } exe || !RunsInstalled(exe)) return;
        var (portable, removed) = await Task.Run(() => (_setup.IsPortable(oldExe), InstallService.RemoveOldCopy(oldExe, exe)));
        try
        {
            if (StartMenuFolder is { } folder && StartMenuShortcut.Target(folder) is { } target &&
                string.Equals(target, oldExe, StringComparison.OrdinalIgnoreCase))
                StartMenuShortcut.Create(folder, exe, Loc.Instance["StartMenu_Description"]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            Log.Error("startmenu", "entry not moved to the installed copy", ex);
        }
        OnPropertyChanged(nameof(StartMenuEntry));
        Log.Info("install", "installed copy started", new { oldExe, portable, removed });
        if (report)
            ShowResult(removed ? Loc.Instance.Format("Setup_Installed", AppInstall.DefaultFolder)
                : portable ? Loc.Instance.Format("Setup_InstalledStick", AppInstall.DefaultFolder, Path.GetDirectoryName(oldExe))
                : Loc.Instance.Format("Setup_OldCopyKept", AppInstall.DefaultFolder, oldExe), removed || portable ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
    }

    [RelayCommand(CanExecute = nameof(SetupIdle))]
    private async Task SetupInstallAsync()
    {
        SetupBusy = true;
        SetupNote = null;
        try
        {
            if (await Installs.InstallAsync(toProgramFiles: true, SetupStartMenu, _setupPortable)) return;
        }
        finally
        {
            SetupBusy = false;
        }
        // Refused because a change, scan or update runs: the offer stays for a second try once it has finished. A failed
        // install says why in the result bar, which the screen of Settings would hide; the card stays.
        if (!ChangeGate.Instance.CanChange)
        {
            SetupNote = Loc.Instance["Setup_Busy"];
            return;
        }
        SetupShown = false;
        OnPropertyChanged(nameof(StartMenuEntry));
    }

    /// <summary>"Use without installing": the exe stays where it is, with a Start menu entry when the box says so.</summary>
    [RelayCommand(CanExecute = nameof(SetupIdle))]
    private async Task SetupRunHereAsync()
    {
        await Installs.InstallAsync(toProgramFiles: false, SetupStartMenu, _setupPortable);
        SetupShown = false;
        InstallOffered = false;
        // What the card said about the app was read with it.
        OnPropertyChanged(nameof(IntroNote));
        BuildBanners();
        OnPropertyChanged(nameof(StartMenuEntry));
    }

    /// <summary>Settings > Install in Program Files: the same screen again.</summary>
    [RelayCommand]
    private void OpenSetup()
    {
        SetupStartMenu = !StartMenuEntry;
        SetupShown = true;
    }
}
