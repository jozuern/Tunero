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

/// <summary>
/// The Windows install media page: where the image comes from, the edition, the changes and the output file, then the
/// build with the banner (stage, percent, elapsed time, Stop). Every choice is picked from a list or checked as typed, an
/// own ISO is read before it can be built, and Build stays off until the choices make a whole request; the engine checks
/// everything again (MediaBuild).
/// </summary>
public sealed partial class InstallMediaViewModel : PageViewModel
{
    protected override IReadOnlyList<Page> ShownOn => [Page.InstallMedia];

    private const string Architecture = MediaChoices.Architecture;
    private const string CatalogArchitecture = MediaChoices.CatalogArchitecture;
    private const int FirstWindows11Build = 22000;
    private static readonly string[] GroupOrder = ["consumer", "microsoft", "xbox", "media", "legacy", "thirdParty", "oem"];

    private readonly IDialogs _dialogs;
    private IMediaCatalogSource _catalog;
    private MediaBuilder _build;
    private InstallMediaSystem _system;
    private readonly Func<CancellationToken, Task>? _cleanLeftovers;
    private ThisPcFacts _pc = new(null, false, null, null, "");
    private string? _pcKeyboard;
    private IReadOnlyList<CultureInfo>? _regionCultures;
    private IReadOnlyList<InputProfile> _keyboardProfiles = [];
    private IReadOnlyList<EsdFile>? _files;
    private IsoInfo? _isoInfo;
    private string? _isoProblem;
    private CancellationTokenSource? _isoRead;

    /// <summary>
    /// The own ISO's length as the last look at the file found it (<see cref="InstallMediaSystem.IsoLength"/>, off the
    /// window's thread); null when it is not there. Build, its note and the space use this, so no refresh asks the file
    /// itself: on a share that went away each such call would hang the window.
    /// </summary>
    private long? _isoBytes;

    /// <summary>Counts the reads of the own ISO: a look at the file that a newer pick overtook is dropped.</summary>
    private int _isoGeneration;

    /// <summary>The apps of each own ISO image read so far, by path and index: package names, or null when the read failed.</summary>
    private readonly Dictionary<(string Iso, int Index), IReadOnlyList<string>?> _imageApps = [];
    private (string Iso, int Index)? _appsReading;
    private CancellationTokenSource? _appsRead;

    /// <summary>The ticks by app name, kept while the list changes with the source and edition (and across a language switch).</summary>
    private readonly Dictionary<string, bool> _ticks = new(StringComparer.OrdinalIgnoreCase);
    private bool _outputPicked;
    private string? _defaultOutput;

    /// <summary>The folder of the last build's ISO, where the next default name goes (null: Downloads).</summary>
    private string? _outputFolder;

    /// <summary>A remembered or loaded download language the catalog has not shown yet, and an own ISO's edition its read has not shown yet.</summary>
    private string? _wantedLanguage, _wantedIsoEdition;

    /// <summary>
    /// With <see cref="_wantedIsoEdition"/>: the image's number in the ISO, which tells apart several images of one edition
    /// (a file's imageIndex, or the image chosen before the ISO is read again); null takes the first image of the edition.
    /// </summary>
    private int? _wantedIsoIndex;

    /// <summary>The edition chosen before the own ISO changed on disk and is read again, as the page showed it; named when the new file lacks it.</summary>
    private string? _keptIsoEdition;

    private List<string> _droppedNames = [];
    private bool _rememberedApplied;
    private const long MaxChoicesBytes = 64 * 1024;
    private bool _demo, _demoProgress;

    /// <summary>The sample stage list --media-demo shows (failure, resume point), built again once the page's choices are there.</summary>
    private (MediaBuildException? Failure, MediaStage? ResumesAt)? _demoStages;
    private CancellationTokenSource? _stop;
    private Task? _running;
    private Task? _cleanup;

    public InstallMediaViewModel(IPageHost owner, IDialogs dialogs, IMediaCatalogSource catalog, MediaBuilder build, InstallMediaSystem system,
        Func<CancellationToken, Task>? cleanLeftovers = null) : base(owner)
    {
        _dialogs = dialogs;
        _catalog = catalog;
        _build = build;
        _system = system;
        _cleanLeftovers = cleanLeftovers;
        _canApplyProfile = system.IsPublishedExe && system.ExePath is not null;
        _applyProfile = _canApplyProfile;
        // Weak: the gate lives as long as the app, and a page model (one per test) must not be kept alive by it.
        var page = new WeakReference<InstallMediaViewModel>(this);
        PropertyChangedEventHandler? onGate = null;
        onGate = (sender, e) =>
        {
            if (page.TryGetTarget(out var media)) media.OnGateChanged(sender, e);
            else ChangeGate.Instance.PropertyChanged -= onGate;
        };
        ChangeGate.Instance.PropertyChanged += onGate;
    }

    // ---- source ----

    /// <summary>Download from Microsoft (true) or the user's own ISO (false).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UseIso))]
    private bool _useDownload = true;

    public bool UseIso
    {
        get => !UseDownload;
        set => UseDownload = !value;
    }

    partial void OnUseDownloadChanged(bool value)
    {
        ShowEditions();
        UpdateImageApps();
        Changed();
    }

    /// <summary>On an ARM64 PC: Tunero builds x64 media only.</summary>
    public string? ArchitectureNote => _pc.Arm64 ? Loc.Instance["Media_X64Only"] : null;

    [ObservableProperty] private bool _isCheckingCatalog;
    [ObservableProperty] private string? _catalogStep;
    [ObservableProperty] private string? _catalogError;

    /// <summary>"Windows 11, build 26300.9711, x64, download 5.9 GB" for the chosen language and edition.</summary>
    [ObservableProperty] private string? _catalogText;

    public bool HasCatalog => _files is not null;

    [ObservableProperty] private IReadOnlyList<FilterOption> _languages = [];
    [ObservableProperty] private FilterOption? _language;

    partial void OnLanguageChanged(FilterOption? value)
    {
        ShowEditions();
        // The download's file changes with the language: its measured apps may differ.
        if (!_buildingLists) UpdateImageApps();
        Changed();
    }

    [ObservableProperty] private string? _isoPath;

    /// <summary>The own ISO is being read (attached, its image list read, detached).</summary>
    [ObservableProperty] private bool _isReadingIso;

    /// <summary>"Windows 11, build 26300.9711, de-DE, x64" for the chosen image of the own ISO.</summary>
    [ObservableProperty] private string? _isoText;

    /// <summary>The read of the ISO that runs now, or a finished task.</summary>
    public Task IsoLoading { get; private set; } = Task.CompletedTask;

    partial void OnIsoPathChanged(string? value)
    {
        IsoLoading = ReadIsoAsync(value);
        Changed();
    }

    // ---- edition ----

    [ObservableProperty] private IReadOnlyList<FilterOption> _editions = [];
    [ObservableProperty] private FilterOption? _edition;

    /// <summary>The edition last chosen for the download: a look at the own ISO and back keeps it.</summary>
    private string? _downloadEdition;

    partial void OnEditionChanged(FilterOption? value)
    {
        if (UseDownload && value is not null) _downloadEdition = value.Key;
        // While the lists are built, BuildListsCore builds the app list itself.
        if (!_buildingLists) UpdateImageApps();
        Changed();
    }

    // ---- changes ----

    [ObservableProperty] private bool _removeApps = true;
    [ObservableProperty] private IReadOnlyList<MediaAppGroup> _appGroups = [];

    public IReadOnlyList<MediaAppRow> AppRows => AppGroups.SelectMany(g => g.Rows).OfType<MediaAppRow>().ToList();

    partial void OnRemoveAppsChanged(bool value) => Changed();

    /// <summary>The apps of the own ISO's chosen edition are being read (DISM lists the image: a few seconds).</summary>
    [ObservableProperty] private bool _isReadingApps;

    partial void OnIsReadingAppsChanged(bool value) => Changed();

    /// <summary>The read of the image's apps that runs now, or a finished task.</summary>
    public Task AppsLoading { get; private set; } = Task.CompletedTask;

    /// <summary>Where the list comes from: the apps a Microsoft image can hold (the download), or what the own ISO's edition holds.</summary>
    public string AppsSourceText =>
        UseDownload ? MeasuredDownloadApps() is not null ? Loc.Instance.Format("Media_AppsFromDownloadMeasured", AppRows.Count) : Loc.Instance["Media_AppsFromDownload"]
        : IsReadingIso || IsReadingApps ? Loc.Instance["Media_AppsReading"]
        : ImageAppsRead(out var read) ? read is null ? Loc.Instance["Media_AppsIsoFailed"] : Loc.Instance.Format("Media_AppsFromIso", AppRows.Count)
        : Loc.Instance["Media_AppsIsoNotRead"];

    /// <summary>What the folded apps card holds: "Apps to remove: 18"; null while it is off (its switch says Off).</summary>
    public string? AppsSummary => RemoveApps ? Loc.Instance.Format("Media_AppsSummary", AppRows.Count(r => r.IsChecked)) : null;

    [ObservableProperty] private bool _skipSetup = true;
    [ObservableProperty] private string _accountNameText = "";

    /// <summary>Why the typed account name cannot be used, or null.</summary>
    public string? AccountProblem => SkipSetup && AccountName.Problem(AccountNameText.Trim()) is { } key ? Loc.Instance[key] : null;

    partial void OnSkipSetupChanged(bool value) => Changed();

    partial void OnAccountNameTextChanged(string value) => Changed();

    [ObservableProperty] private IReadOnlyList<FilterOption> _regions = [];
    [ObservableProperty] private FilterOption? _region;
    [ObservableProperty] private IReadOnlyList<FilterOption> _keyboards = [];
    [ObservableProperty] private FilterOption? _keyboard;

    /// <summary>A region brings the keyboard Windows sets up first for it, until the user picked a keyboard.</summary>
    partial void OnRegionChanged(FilterOption? value)
    {
        if (!_buildingLists && !_keyboardPicked && value is not null && Pick(Keyboards, DefaultKeyboard(value.Key)) is { } keyboard)
            SetKeyboard(keyboard);
        Changed();
    }

    partial void OnKeyboardChanged(FilterOption? value)
    {
        if (!_buildingLists && !_settingKeyboard) _keyboardPicked = true;
        Changed();
    }

    private bool _buildingLists, _settingKeyboard, _keyboardPicked;

    /// <summary>Sets the keyboard for the user (from this PC or the region), so it does not count as picked by hand.</summary>
    private void SetKeyboard(FilterOption? keyboard)
    {
        _settingKeyboard = true;
        try
        {
            Keyboard = keyboard;
        }
        finally
        {
            _settingKeyboard = false;
        }
    }

    /// <summary>What the folded setup card holds: "Account Anna, format German (Austria)"; null while it is off.</summary>
    public string? SetupSummary => SkipSetup ? InstallMediaSummary.SetupLine(AccountNameText, Region?.Text) : null;

    [ObservableProperty] private bool _applyProfile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProfileNote))]
    private bool _canApplyProfile;

    /// <summary>Why the profile cannot go on the media (a build that is not the published exe).</summary>
    public string? ProfileNote => CanApplyProfile ? null : Loc.Instance["Media_ProfileNeedsRelease"];

    [ObservableProperty] private IReadOnlyList<FilterOption> _profiles = [];
    [ObservableProperty] private FilterOption? _profile;

    partial void OnApplyProfileChanged(bool value) => Changed();

    partial void OnProfileChanged(FilterOption? value) => Changed();

    /// <summary>What the folded profile card holds: the profile's name; null while it is off (<see cref="ProfileNote"/> says why it cannot be on).</summary>
    public string? ProfileSummary => ApplyProfile && CanApplyProfile ? Profile?.Text : null;

    // ---- apps to install ----

    /// <summary>The copied Tunero installs the ticked apps with winget at the first sign-in (off when the page opens).</summary>
    [ObservableProperty] private bool _installApps;

    /// <summary>The app catalog's machine-wide apps by category, none ticked when the page opens.</summary>
    [ObservableProperty] private IReadOnlyList<MediaAppGroup> _installGroups = [];

    public IReadOnlyList<MediaInstallRow> InstallRows => InstallGroups.SelectMany(g => g.Rows).OfType<MediaInstallRow>().ToList();

    private readonly HashSet<string> _installTicks = new(StringComparer.Ordinal);

    partial void OnInstallAppsChanged(bool value) => Changed();

    /// <summary>The apps need the Tunero copy, which goes on the media with the profile.</summary>
    public bool CanInstallApps => ApplyProfile && CanApplyProfile;

    /// <summary>
    /// The Install apps switch: on only while the apps go on the media. With the profile off it is greyed and shows Off
    /// (the note says why), keeping the choice for when the profile is on again: "On" there named apps the media would
    /// not install.
    /// </summary>
    public bool InstallAppsSwitch
    {
        get => InstallApps && CanInstallApps;
        set => InstallApps = value;
    }

    public string? InstallNote => CanInstallApps ? null : Loc.Instance["Media_InstallNeedsProfile"];

    /// <summary>What the folded install card holds: "5 apps"; null while it is off (<see cref="InstallNote"/> says why it cannot be on).</summary>
    public string? InstallSummary => InstallApps && CanInstallApps ? Loc.Instance.Format("Media_InstallSummary", InstallRows.Count(r => r.IsChecked)) : null;

    private void BuildInstallGroups()
    {
        var lang = Lang;
        var open = InstallGroups.Where(g => g.IsExpanded).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        // The catalog lists its apps grouped, in the order the Install page shows them.
        InstallGroups = MediaChoices.InstallableApps(CatalogData.Current.Apps)
            .GroupBy(a => a.Category)
            .Select(g => new MediaAppGroup(g.Key, Labels.Current.Get(lang, $"appCategory.{g.Key}"),
                g.Select(a => new MediaInstallRow(a, lang, _installTicks.Contains(a.Id))).ToList())
            {
                IsExpanded = open.Contains(g.Key),
            })
            .ToList();
        foreach (var row in InstallRows)
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(MediaPickRow.IsChecked)) return;
                if (row.IsChecked) _installTicks.Add(row.Key);
                else _installTicks.Remove(row.Key);
                OnPropertyChanged(nameof(InstallSummary));
                NotifySummary();
            };
        OnPropertyChanged(nameof(InstallRows));
    }

    // ---- install image ----

    /// <summary>Smaller ISO (install.esd with recovery compression, the build takes longer) or, off, Faster build (install.wim).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FasterBuild))]
    private bool _smallerIso;

    public bool FasterBuild
    {
        get => !SmallerIso;
        set => SmallerIso = !value;
    }

    partial void OnSmallerIsoChanged(bool value) => Changed();

    // ---- expert ----

    [ObservableProperty] private bool _allowUnsupported;

    partial void OnAllowUnsupportedChanged(bool value)
    {
        // Later upgrades without the checks only belong to media that skips them at the installation too.
        if (!value) AllowUnsupportedUpgrades = false;
        Changed();
    }

    /// <summary>Expert, not yet tested: PCs installed from the ISO accept later upgrades without the hardware checks (a registry value written into install.wim; needs <see cref="AllowUnsupported"/>).</summary>
    [ObservableProperty] private bool _allowUnsupportedUpgrades;

    partial void OnAllowUnsupportedUpgradesChanged(bool value) => Changed();

    /// <summary>Expert: keep automatic device encryption off in every PC installed from the ISO (a registry value written into install.wim).</summary>
    [ObservableProperty] private bool _preventDeviceEncryption;

    partial void OnPreventDeviceEncryptionChanged(bool value) => Changed();

    /// <summary>Expert: keep no space reserved for updates in every PC installed from the ISO (a registry value written into install.wim).</summary>
    [ObservableProperty] private bool _noReservedStorage;

    partial void OnNoReservedStorageChanged(bool value) => Changed();

    /// <summary>Expert: also remove apps of the own ISO's image that the reviewed list does not cover (off, none ticked).</summary>
    [ObservableProperty] private bool _removeUnreviewed;

    partial void OnRemoveUnreviewedChanged(bool value) => Changed();

    [ObservableProperty] private IReadOnlyList<MediaUnreviewedRow> _unreviewedRows = [];

    private readonly HashSet<string> _unreviewedTicks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Only an own ISO's image is read before the build: the download's apps are known only while it builds.</summary>
    public string UnreviewedSourceText =>
        UseDownload ? MeasuredDownloadApps() is not null ? Loc.Instance["Media_UnreviewedNoneDownload"] : Loc.Instance["Media_UnreviewedDownload"]
        : IsReadingIso || IsReadingApps ? Loc.Instance["Media_AppsReading"]
        : ImageAppsRead(out var read) ? read is null ? Loc.Instance["Media_AppsIsoFailed"]
            : UnreviewedRows.Count == 0 ? Loc.Instance["Media_UnreviewedNone"] : Loc.Instance.Format("Media_UnreviewedFound", UnreviewedRows.Count)
        : Loc.Instance["Media_AppsIsoNotRead"];

    /// <summary>What the folded card holds, null while it is off; with the download, why its switch is off (the reason is in the folded part too).</summary>
    public string? UnreviewedSummary =>
        UseDownload ? Loc.Instance["Media_UnreviewedOnlyIso"]
        : RemoveUnreviewed ? Loc.Instance.Format("Media_AppsSummary", UnreviewedRows.Count(r => r.IsChecked))
        : null;

    private void BuildUnreviewedRows()
    {
        var apps = !UseDownload && ImageAppsRead(out var read) && read is not null ? MediaChoices.UnreviewedApps(CatalogData.Current.Appx, read) : [];
        UnreviewedRows = apps.Order(StringComparer.OrdinalIgnoreCase).Select(name => new MediaUnreviewedRow(name, _unreviewedTicks.Contains(name))).ToList();
        foreach (var row in UnreviewedRows)
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(MediaPickRow.IsChecked)) return;
                if (row.IsChecked) _unreviewedTicks.Add(row.Key);
                else _unreviewedTicks.Remove(row.Key);
                OnPropertyChanged(nameof(UnreviewedSummary));
                NotifySummary();
            };
    }

    /// <summary>Remove optional Windows parts (WordPad, speech data, Recall and others) from the image: off, none ticked.</summary>
    [ObservableProperty] private bool _removeParts;

    partial void OnRemovePartsChanged(bool value) => Changed();

    [ObservableProperty] private IReadOnlyList<MediaPartRow> _partRows = [];

    private readonly HashSet<string> _partTicks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What the folded parts card holds: "Parts to remove: 3" (with the parts a ticked one takes along); null while it is off.</summary>
    public string? PartsSummary => RemoveParts
        ? Loc.Instance.Format("Media_PartsSummary", MediaParts.WithImplied(CatalogData.Current.MediaParts, PartRows.Where(r => r.IsChecked).Select(r => r.Key)).Count)
        : null;

    /// <summary>The parts in the current language, the ticks kept by id.</summary>
    private void BuildPartRows()
    {
        var lang = Lang;
        PartRows = CatalogData.Current.MediaParts.Select(p => new MediaPartRow(p, lang, _partTicks.Contains(p.Id))).ToList();
        foreach (var row in PartRows)
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(MediaPickRow.IsChecked)) return;
                if (row.IsChecked) _partTicks.Add(row.Key);
                else _partTicks.Remove(row.Key);
                OnPropertyChanged(nameof(PartsSummary));
                NotifySummary();
            };
    }

    /// <summary>The change cards start folded; the demo can unfold them for screenshots.</summary>
    [ObservableProperty] private bool _expandOptions;

    // ---- commands ----

    /// <summary>Asks Microsoft's catalog for the newest Windows 11 (the page's first network use, started by the user).</summary>
    [RelayCommand]
    public async Task CheckCatalogAsync()
    {
        if (IsCheckingCatalog) return;
        IsCheckingCatalog = true;
        CatalogError = null;
        try
        {
            var progress = new Progress<string>(step => CatalogStep = Loc.Instance[$"Media_CatalogStep_{step}"]);
            _files = await _catalog.LoadAsync(Architecture, progress, CancellationToken.None);
            ShowCatalog();
        }
        catch (MediaDownloadException ex)
        {
            Log.Warn("media", $"catalog: {ex.Step} failed: {ex.Message}");
            CatalogError = Loc.Instance.Format("Media_CatalogFailed", Loc.Instance[$"Media_CatalogStep_{ex.Step}"]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A timeout's TaskCanceledException included: nothing here is cancelled by the user.
            // The message is for the log: the page names no step it cannot know.
            Log.Warn("media", $"catalog failed: {ex.GetType().Name}: {ex.Message}");
            CatalogError = Loc.Instance.Format("Media_CatalogFailed", Loc.Instance["Media_CatalogStepUnknown"]);
        }
        finally
        {
            CatalogStep = null;
            IsCheckingCatalog = false;
        }
    }

    [RelayCommand]
    private void PickOutput()
    {
        var current = OutputPath;
        // Only a local folder is looked at: a share that dropped would hold the window until the network gives up, and Build refuses it anyway.
        var folder = current is not null && MediaChoices.IsLocalOutput(current) && Path.GetDirectoryName(current) is { } f && Directory.Exists(f)
            ? f : _pc.DownloadsFolder;
        if (_dialogs.PickSaveFile(Path.GetFileName(current) ?? "Windows11_Tunero.iso", Loc.Instance["Media_IsoFiles"], ".iso", folder) is not { } path) return;
        _outputPicked = true;
        OutputPath = path;
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (ResultIso is { } iso) _system.ShowInExplorer(iso);
    }

    [RelayCommand(CanExecute = nameof(HasLog))]
    private void ShowLog()
    {
        if (ResultLogPath is { } log) _system.ShowInExplorer(log);
    }

    private bool HasLog => ResultLogPath is not null;

    partial void OnResultLogPathChanged(string? value) => ShowLogCommand.NotifyCanExecuteChanged();

    [RelayCommand(CanExecute = nameof(HasHash))]
    private void CopyHash()
    {
        if (ResultSha256 is { } hash && !_system.CopyText(hash)) Owner.ShowResult(Loc.Instance["Log_CopyFailed"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }

    private bool HasHash => ResultSha256 is not null;

    partial void OnResultSha256Changed(string? value) => CopyHashCommand.NotifyCanExecuteChanged();

    /// <summary>The failure card's link to the stage that stopped: the list scrolls into view.</summary>
    [RelayCommand]
    private void ShowStage() => StagesShown?.Invoke(this, EventArgs.Empty);

    /// <summary>The summary bar's failure note: the Build card with the reason, the log and Resume scrolls into view.</summary>
    [RelayCommand]
    private void ShowFailedBuild() => ResultShown?.Invoke(this, EventArgs.Empty);

    /// <summary>The summary bar says that the last build failed, while no build runs (the Build card at the page's end says why).</summary>
    public bool ShowFailedBar => HasFailed && !IsBuilding;
}
