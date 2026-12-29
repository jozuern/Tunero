using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Apps;

namespace Optimizer.App.ViewModels;

public sealed partial class AppRow(AppEntry app, string lang, bool installed) : ObservableObject
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Name;

    public AppEntry App { get; } = app;
    public string Name => App.Name;
    public string Text { get; } = app.Text(lang);
    public bool PerUser => App.Scope == AppScope.User;

    /// <summary>Category heading above the first app of each category the search and the category filter leave in view.</summary>
    [ObservableProperty] private string? _groupHeader;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSelect))]
    private bool _installed = installed;

    /// <summary>Ticked for "Install selected".</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>Only what is not here yet can be ticked, and not while its own install runs.</summary>
    public bool CanSelect => !Installed && !IsInstalling;

    /// <summary>Tells the page that a tick changed.</summary>
    internal Action<AppRow>? SelectionChanged { get; init; }

    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke(this);

    /// <summary>"Select Discord": what a screen reader says for the check box.</summary>
    public string SelectLabel => Loc.Instance.Format("Programs_SelectName", Name);

    /// <summary>The icon of the installed program; null (not installed, or it has none) shows the neutral one.</summary>
    [ObservableProperty] private IconFile? _icon;

    /// <summary>"Install Discord": what a screen reader says for the button (each row has one).</summary>
    public string InstallLabel => Loc.Instance.Format("Apps_InstallName", Name);

    public string UpdateLabel => Loc.Instance.Format("Apps_UpdateName", Name);

    /// <summary>
    /// Installed for the whole PC (per-user apps update in their own installer) and "Check for updates" found a newer
    /// version in winget. Before a check nothing is known, so the row shows no Update button.
    /// </summary>
    public bool CanUpdate => Installed && !PerUser && AvailableVersion is not null;

    private bool _updatesChecked;

    /// <summary>The newer version winget offers, after "Check for updates".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUpdate))]
    private string? _availableVersion;

    /// <summary>What the update check found for this app: a newer version ("23.01 to 26.04"), or none.</summary>
    public void ShowUpdate(WingetUpgrade? upgrade)
    {
        if (!Installed || PerUser) return;
        _updatesChecked = true;
        AvailableVersion = upgrade?.Available;
        StateText = upgrade is null ? Loc.Instance["Apps_UpToDate"] : Loc.Instance.Format("Apps_UpdateAvailable", upgrade.Version, upgrade.Available);
        OnPropertyChanged(nameof(CanUpdate));
    }

    /// <summary>Back to the state before a check (after Update all): the row says "Installed" until the next check.</summary>
    public void ForgetUpdateCheck()
    {
        if (!_updatesChecked) return;
        _updatesChecked = false;
        AvailableVersion = null;
        StateText = Installed ? Loc.Instance["Apps_Installed"] : "";
        OnPropertyChanged(nameof(CanUpdate));
    }

    partial void OnInstalledChanged(bool value)
    {
        if (value) IsSelected = false;
        OnPropertyChanged(nameof(CanUpdate));
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSelect))]
    private bool _isInstalling;
    [ObservableProperty] private string _stateText = installed ? Loc.Instance["Apps_Installed"] : "";
}

/// <summary>A package from a winget search: not on the reviewed list, installed only after its own confirmation.</summary>
public sealed partial class WingetResultRow(WingetSearchResult package) : ObservableObject
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Name;

    public WingetSearchResult Package { get; } = package;
    public string Name => Package.Name;
    public string Meta { get; } = Loc.Instance.Format("Apps_SearchMeta", package.Id, package.Version);
    public string InstallLabel => Loc.Instance.Format("Apps_InstallName", Name);

    [ObservableProperty] private bool _isInstalling;
    [ObservableProperty] private string _stateText = "";
}

/// <summary>A program winget can update, on the Updates card: Update all installs it unless it is left out.</summary>
public sealed class UpgradeRow(WingetUpgrade upgrade)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Name;

    public WingetUpgrade Upgrade { get; } = upgrade;
    public string Name => Upgrade.Name;
    public string Meta { get; } = Loc.Instance.Format("Apps_UpgradeMeta", upgrade.Id, upgrade.Version, upgrade.Available);
    public string LeaveOutLabel => Loc.Instance.Format("Apps_LeaveOutName", Name);
}

/// <summary>A program left out of Update all with a winget pin.</summary>
public sealed class LeftOutRow(WingetSearchResult pinned)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Name;

    public WingetSearchResult Pinned { get; } = pinned;
    public string Name => Pinned.Name;
    public string Id => Pinned.Id;
    public string TakeBackLabel => Loc.Instance.Format("Apps_TakeBackName", Name);
}

/// <summary>A package manager or developer tool on the Package managers card.</summary>
public sealed partial class ManagerRow(PackageManagerInfo info) : ObservableObject
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Name;

    public PackageManagerInfo Info { get; } = info;
    public string Name => Info.Name;
    /// <summary>The tool's own version; for pip the version of the Python it belongs to, labelled as such.</summary>
    public string VersionText { get; } = info.Version is not { } v ? ""
        : info.Kind == ManagerKind.Pip ? Loc.Instance.Format("Apps_PythonVersion", v)
        : Loc.Instance.Format("Apps_ManagerVersion", v);

    /// <summary>The check mark: Update all runs it.</summary>
    public bool Included => Info.InUpdateAll;

    public string StatusText { get; } = info.InUpdateAll ? Loc.Instance["Apps_ManagerIncluded"] : Loc.Instance["Apps_ManagerExcluded"];

    /// <summary>What Update all does with it, or for a developer tool what its command does.</summary>
    public string Meta { get; } = (info.Kind, info.Run) switch
    {
        (ManagerKind.Winget, ManagerRun.Elevated) when info.UserPath is null => Loc.Instance["Apps_HowWingetMachine"],
        (ManagerKind.Winget, ManagerRun.Elevated) => Loc.Instance["Apps_HowWinget"],
        (ManagerKind.Winget, _) => Loc.Instance["Apps_HowWingetUser"],
        (ManagerKind.Chocolatey, ManagerRun.Elevated) => Loc.Instance["Apps_HowChoco"],
        (ManagerKind.Chocolatey, _) when info.TooOld => Loc.Instance["Apps_HowChocoTooOld"],
        (ManagerKind.Chocolatey, _) => Loc.Instance["Apps_HowChocoUntrusted"],
        (ManagerKind.Scoop, _) => Loc.Instance["Apps_HowScoop"],
        (ManagerKind.Store, _) => Loc.Instance["Apps_HowStore"],
        (ManagerKind.Npm, _) => Loc.Instance["Apps_DevNpm"],
        (ManagerKind.Pip, _) when info.CommandPrompt => Loc.Instance["Apps_DevPip"] + " " + Loc.Instance["Apps_DevInCommandPrompt"],
        (ManagerKind.Pip, _) => Loc.Instance["Apps_DevPip"],
        (ManagerKind.DotnetTools, _) => Loc.Instance["Apps_DevDotnet"],
        _ => info.Commands is [PackageManagers.CargoUpdateAll] ? Loc.Instance["Apps_DevCargoUpdate"] : Loc.Instance["Apps_DevCargo"],
    };

    /// <summary>The developer tool's commands, one per line, as they are copied.</summary>
    public string CommandText { get; } = string.Join(Environment.NewLine, info.Commands);

    public string CopyLabel => Loc.Instance.Format("Apps_CopyCommandName", Name);

    [ObservableProperty] private string _copyState = "";
}

/// <summary>
/// A package from Chocolatey's update list. A language switch relabels the row instead of replacing it: an update that
/// runs keeps its row, so its Update button stays off until it ends.
/// </summary>
public sealed partial class ChocolateyUpdateRow(ChocolateyOutdated package) : ObservableObject
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Name;

    public ChocolateyOutdated Package { get; } = package;
    public string Name => Package.Id;
    public string Meta => Loc.Instance.Format("Apps_ChocoMeta", Package.Current, Package.Available);
    public string UpdateLabel => Loc.Instance.Format("Apps_UpdateName", Name);

    [ObservableProperty] private bool _isUpdating;
    [ObservableProperty] private bool _updated;
    [ObservableProperty] private string _stateText = "";

    /// <summary>The state line as a function, so a language switch can say it again in the new language.</summary>
    private Func<string>? _state;

    public void ShowState(Func<string>? state)
    {
        _state = state;
        StateText = state?.Invoke() ?? "";
    }

    public void Relabel()
    {
        OnPropertyChanged(nameof(Meta));
        OnPropertyChanged(nameof(UpdateLabel));
        if (_state is not null) StateText = _state();
    }
}

public sealed record DriverItem(string Device, string ClassText, string Provider, string Version, string DateText, string AgeText, bool Old)
{
    // What screen readers announce for this item in a list or combo box: the age is part of what the row says.
    public override string ToString() => AgeText.Length == 0 ? Device : $"{Device}, {AgeText}";

    /// <summary>Class, provider and version, then the date; a driver without one of them shows no empty part.</summary>
    public string MetaText => string.Join(", ", new[] { ClassText, $"{Provider} {Version}".Trim(), DateText }.Where(x => x.Length > 0));

    /// <summary>Heading above the first driver of an update source ("Update source: Intel"), with one link for the group.</summary>
    public string? GroupHeader { get; init; }

    public string? GroupUrl { get; init; }

    /// <summary>The page, for the row's menu: a menu stands outside the page's own tree.</summary>
    public AppsViewModel? Page { get; init; }

    public string DeviceId { get; init; } = "";

    /// <summary>What Windows Update has for the device; null when it has nothing or was not asked.</summary>
    public Optimizer.Core.Apps.DriverOffer? Offer { get; init; }

    /// <summary>"Windows Update has version 24.40.0.4 (23 MB)".</summary>
    public string? OfferText => Offer is not { } o ? null : o.Version is { } version
        ? Loc.Instance.Format("Drv_OfferText", version, Optimizer.Core.Platform.ByteSize.Format(o.Bytes))
        : Loc.Instance.Format("Drv_OfferTextNoVersion", Optimizer.Core.Platform.ByteSize.Format(o.Bytes));

    /// <summary>Windows found no driver for the device: the first one is installed, not updated.</summary>
    public bool NeedsDriver { get; init; }

    internal string InstallKey => NeedsDriver ? "Drv_InstallNew" : "Drv_InstallButton";
    public string InstallButton => Loc.Instance[InstallKey];
    public string InstallName => $"{InstallButton}, {Device}";
    public bool CanGoBack { get; init; }
    public string MoreName => Loc.Instance.Format("Startup_MoreOptionsName", Device);

    /// <summary>The device does not work: its state stands where a driver's age does, in the same caution color.</summary>
    public bool IsProblem { get; init; }

    /// <summary>The row of a device that does not work: what it is, and the state with Device Manager's code.</summary>
    public static DriverItem Of(Optimizer.Core.Hardware.Probes.ProblemDevice d) => new(d.DisplayName, d.Use switch
    {
        Optimizer.Core.Hardware.Probes.DeviceUse.Graphics => Loc.Instance["DrvClass_DISPLAY"],
        Optimizer.Core.Hardware.Probes.DeviceUse.Network => Loc.Instance["DrvClass_NET"],
        Optimizer.Core.Hardware.Probes.DeviceUse.Bluetooth => Loc.Instance["DrvClass_BLUETOOTH"],
        Optimizer.Core.Hardware.Probes.DeviceUse.Sound => Loc.Instance["DrvClass_MEDIA"],
        Optimizer.Core.Hardware.Probes.DeviceUse.Storage => Loc.Instance["DrvClass_SCSIADAPTER"],
        _ => "",
    }, "", "", "", Loc.Instance.Format(d.Code switch
    {
        Optimizer.Core.Hardware.Probes.ProblemDevice.NoDriver => "Drv_StateNoDriver",
        10 => "Drv_StateNotStarted",
        43 => "Drv_StateStopped",
        48 or 52 => "Drv_StateBlocked",
        _ => "Drv_StateFailed",
    }, d.Code), false) { IsProblem = true };

    /// <summary>What a screen reader says for the group's button: one name for every maker's button did not say whose page opens.</summary>
    public string GroupLinkName => $"{Loc.Instance["Drv_Update"]}, {GroupHeader}";

    /// <summary>
    /// A graphics, network or audio driver more than two years old: worth a look for an update, which the age says in
    /// words (the caution color only repeats it). Whether a newer one exists is not known here.
    /// </summary>
    public static bool IsOld(int? ageDays, string driverClass) => ageDays > 2 * 365 && driverClass is "DISPLAY" or "NET" or "MEDIA";

    /// <summary>
    /// The date in the app language ("10.08.2018", for the caption) and a rounded age ("about 8 years old", on the right of
    /// the card; for an <paramref name="old"/> driver "about 8 years old, check for an update"). A placeholder date is not
    /// shown; the age place says that the package gives no real one.
    /// </summary>
    public static (string Date, string Age) Describe(DateTime? date, int? ageDays, bool old = false)
    {
        if (date is not { } d) return ("", "");
        if (ageDays is not { } a) return ("", Loc.Instance["Drv_NoRealDate"]);
        var shown = Services.DateText.Date(d);
        // A date after today (some inbox drivers carry one) has no meaningful age.
        if (a < 0) return (shown, "");
        var age = a < 60 ? Loc.Instance["Drv_AgeNew"]
            : a < 730 ? Loc.Instance.Format("Drv_AgeMonths", (int)Math.Round(a / 30.44))
            : Loc.Instance.Format(old ? "Drv_AgeOld" : "Drv_AgeYears", (int)Math.Round(a / 365.25));
        return (shown, age);
    }
}

/// <summary>A desktop program in the uninstall list.</summary>
public sealed partial class ProgramRow(DesktopProgram program, IconFile? icon = null) : ObservableObject
{
    /// <summary>The icon the program registered for the list; null shows the neutral one.</summary>
    public IconFile? Icon { get; } = icon;

    public DesktopProgram Program { get; } = program;
    public string Name => Program.Name;

    /// <summary>Publisher, version and install date.</summary>
    public string Meta => string.Join(", ", new[]
    {
        Program.Publisher, Program.Version,
        Program.InstallDate is { } installed ? DateText.Date(installed) : null,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>
    /// The size in a column of its own before the button: sorted by size, it is the number people scan for. A program
    /// that reports none says so instead of leaving a gap.
    /// </summary>
    public string SizeText => Program.SizeKb is { } kb ? CleanupViewModel.Size(kb * 1024) : Loc.Instance["Programs_SizeUnknown"];

    public bool HasSize => Program.SizeKb is not null;

    /// <summary>After a language switch: the row stays (an uninstall may write to it), its texts follow the new language.</summary>
    public void Relabel()
    {
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(ActionText));
        OnPropertyChanged(nameof(ProblemText));
        OnPropertyChanged(nameof(UninstallLabel));
        OnPropertyChanged(nameof(SelectLabel));
    }

    /// <summary>
    /// The program's own uninstaller is missing or broken (<see cref="BrokenUninstall"/>): the row says so, and its button
    /// removes what is left instead.
    /// </summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ProblemText), nameof(ActionText), nameof(UninstallLabel))] private UninstallProblem? _problem;

    public string? ProblemText => Problem is { } problem ? Loc.Instance[$"Programs_Problem{problem}"] : null;

    /// <summary>The button: "Uninstall", or "Remove what is left".</summary>
    public string ActionText => Loc.Instance[Problem is null ? "Programs_Uninstall" : "Programs_RemoveEntry"];

    /// <summary>Windows Installer gave up on this program: Microsoft's page about that, as a link in the row.</summary>
    [ObservableProperty] private string? _helpLink;

    [ObservableProperty] private string? _stateText;
    [ObservableProperty] private bool _isRemoving;
    [ObservableProperty] private bool _isSelected;

    /// <summary>Tells the page that the number of selected programs changed.</summary>
    internal Action? SelectionChanged { get; init; }

    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke();

    /// <summary>"Uninstall Steam": what a screen reader says for the button (each row has one).</summary>
    public string UninstallLabel => Loc.Instance.Format(Problem is null ? "Programs_UninstallName" : "Programs_RemoveEntryName", Name);

    public string SelectLabel => Loc.Instance.Format("Programs_SelectName", Name);
}

/// <summary>A folder or shortcut an uninstalled program left behind, offered for the Recycle Bin.</summary>
public sealed partial class LeftoverRow(Leftover leftover, string program) : ObservableObject
{
    public Leftover Leftover { get; } = leftover;
    public string ProgramName { get; } = program;
    public string Path => Leftover.Path;

    /// <summary>"Folder, 120 MB, left by App", in the language of the moment: a language switch builds new rows.</summary>
    public string Meta { get; } = leftover.LastChangeUtc is { } changed
        ? Loc.Instance.Format("Leftovers_OrphanMeta", CleanupViewModel.Size(leftover.Bytes), DateText.Date(changed.ToLocalTime()))
        : leftover.Kind == LeftoverKind.Folder
        ? Loc.Instance.Format("Leftovers_FolderMeta", CleanupViewModel.Size(leftover.Bytes), program)
        : Loc.Instance.Format("Leftovers_ShortcutMeta", program);

    [ObservableProperty] private bool _selected = true;
    [ObservableProperty] private string? _stateText;
}
