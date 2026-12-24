using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Platform;

namespace Optimizer.App.ViewModels;

/// <summary>A place that takes space and is not the Cleanup page's to empty: what is there, and the way to it.</summary>
public sealed record SpacePlace(string Title, string Text, string ButtonText, ICommand Command)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Title;
}

/// <summary>The head of the page: how much is free, the free space the user wants, and where else the space is.</summary>
public sealed partial class CleanupViewModel
{
    private const long Gb = 1L << 30;

    /// <summary>The free space to choose from, in GB; only what the drive can hold is offered.</summary>
    internal static readonly int[] GoalSizes = [10, 20, 50, 100, 200, 500, 1000];

    /// <summary>A program below this size is not worth a name on this page.</summary>
    private const long LargeProgram = Gb;

    internal static readonly TimeSpan OldDownload = TimeSpan.FromDays(90);

    /// <summary>Where the goal is kept; the window passes its own settings and how they are saved.</summary>
    internal AppSettings Settings { get; init; } = new();
    internal Action SaveSettings { get; init; } = () => { };

    /// <summary>Opens Remove apps with the installed programs, the largest first. The window's.</summary>
    internal Action OpenPrograms { get; init; } = () => { };

    /// <summary>Opens the Storage page. The window's.</summary>
    internal Action OpenStorage { get; init; } = () => { };

    /// <summary>The drive Windows is on; null when it cannot be read. Tests give their own.</summary>
    internal Func<DriveRow?> ReadSystemDrive { get; init; } = () =>
    {
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))!);
            return new DriveRow(d.RootDirectory.FullName, d.TotalSize, d.AvailableFreeSpace);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    };

    /// <summary>Opens a folder, or a file with its arguments, as the signed-in user; tests start nothing.</summary>
    internal Func<string, string?, bool> OpenAsUser { get; init; } = (file, arguments) =>
        DeElevatedLauncher.Open(file, arguments, services.Elevation) != DeElevatedLauncher.Path.Failed;

    /// <summary>The files under a folder that did not change since the time; tests give their own.</summary>
    internal Func<string, DateTime, OldFiles> CountOldFiles { get; init; } = OldFiles.In;

    /// <summary>The drive the head is about.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FreeText))]
    [NotifyPropertyChangedFor(nameof(IsLow))]
    [NotifyPropertyChangedFor(nameof(Goals))]
    private DriveRow? _systemDrive;

    /// <summary>"547 GB free of 953 GB on C:"; null while it is not known.</summary>
    public string? FreeText => SystemDrive is not { } d ? null : Loc.Instance.Format("Cleanup_FreeOf", Size(d.Free), Size(d.Total), d.Root.TrimEnd('\\'));

    public bool IsLow => SystemDrive?.IsLow == true;

    /// <summary>Bytes of the system drive the selection frees; the Recycle Bin of another drive brings nothing here.</summary>
    [ObservableProperty] private long _selectedHere;

    /// <summary>How far the goal is and whether the selection reaches it; null without a goal.</summary>
    [ObservableProperty] private string? _goalText;

    /// <summary>The goal in bytes for the bar; 0 without one.</summary>
    [ObservableProperty] private long _goalBytes;

    public IReadOnlyList<FilterOption> Goals =>
    [
        new("0", Loc.Instance["Cleanup_GoalNone"]),
        .. GoalSizes.Where(g => SystemDrive is { } d && g * Gb < d.Total).Select(g => new FilterOption(g.ToString(CultureInfo.InvariantCulture), Loc.Instance.Format("Cleanup_GoalFree", g))),
    ];

    /// <summary>
    /// The chosen goal (a <see cref="Goals"/> key). A goal this drive cannot hold (the settings came from another PC) shows as
    /// none and is kept. The box writes null while its options change: that is no choice.
    /// </summary>
    public string? Goal
    {
        get => Goals.FirstOrDefault(g => g.Key == Settings.SpaceGoalGb.ToString(CultureInfo.InvariantCulture))?.Key ?? "0";
        set
        {
            if (value is null || value == Goal || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var gb)) return;
            Settings.SpaceGoalGb = gb;
            SaveSettings();
            OnPropertyChanged();
            UpdateGoal();
            Announcer.Say(GoalText);
        }
    }

    private async Task ReadSystemDriveAsync()
    {
        SystemDrive = await Task.Run(ReadSystemDrive);
        OnPropertyChanged(nameof(Goal));
    }

    private void UpdateGoal()
    {
        SelectedHere = SystemDrive is not { } d ? 0 : Rows.Where(r => r.Checked).Sum(r => r.Scan?.BytesOn(d.Root) ?? 0);
        GoalBytes = long.Parse(Goal!, CultureInfo.InvariantCulture) * Gb;
        GoalText = SystemDrive is not { } drive || GoalBytes == 0 ? null : GoalLine(drive.Free, GoalBytes, SelectedHere);
    }

    internal static string GoalLine(long free, long goal, long selected)
    {
        var l = Loc.Instance;
        var missing = goal - free;
        return missing <= 0 ? l.Format("Cleanup_GoalReached", goal / Gb)
            : selected >= missing ? l.Format("Cleanup_GoalEnough", Size(missing))
            : selected > 0 ? l.Format("Cleanup_GoalShort", Size(missing), Size(selected), Size(missing - selected))
            : l.Format("Cleanup_GoalNothing", Size(missing));
    }

    private void RelabelSpace()
    {
        OnPropertyChanged(nameof(FreeText));
        OnPropertyChanged(nameof(Goals));
        OnPropertyChanged(nameof(Goal));
        ShowElsewhere();
    }

    // ---------------- where else the space is ----------------

    public ObservableCollection<SpacePlace> Elsewhere { get; } = [];

    private IReadOnlyList<DesktopProgram> _largest = [];
    private OldFiles _oldDownloads;
    private string? _downloads;

    private async Task ReadElsewhereAsync()
    {
        (_largest, _downloads, _oldDownloads) = await Task.Run(() =>
        {
            var largest = Programs.Read(services.Context.Registry).Where(p => p.SizeKb * 1024 >= LargeProgram).OrderByDescending(p => p.SizeKb).Take(3).ToList();
            var downloads = services.SessionDownloadsFolder();
            return (largest, downloads, downloads is null ? default : CountOldFiles(downloads, DateTime.UtcNow - OldDownload));
        });
        ShowElsewhere();
    }

    private void ShowElsewhere()
    {
        var l = Loc.Instance;
        Elsewhere.Clear();
        Elsewhere.Add(new SpacePlace(l["Cleanup_PlacePrograms"],
            _largest.Count == 0 ? l["Cleanup_PlaceProgramsText"] : l.Format("Cleanup_PlaceProgramsLargest", string.Join(", ", _largest.Select(p => $"{p.Name} ({Size(p.SizeKb!.Value * 1024)})"))),
            l["Cleanup_PlaceProgramsOpen"], OpenProgramsPageCommand));
        if (_oldDownloads.Files > 0)
            Elsewhere.Add(new SpacePlace(l["Cleanup_PlaceDownloads"],
                _oldDownloads.Files == 1 ? l.Format("Cleanup_PlaceDownloadsOne", Size(_oldDownloads.Bytes)) : l.Format("Cleanup_PlaceDownloadsText", Size(_oldDownloads.Bytes), _oldDownloads.Files),
                l["Cleanup_PlaceDownloadsOpen"], OpenDownloadsCommand));
        Elsewhere.Add(new SpacePlace(l["Cleanup_PlaceStorage"], l["Cleanup_PlaceStorageText"], l["Cleanup_PlaceStorageOpen"], OpenStoragePageCommand));
    }

    [RelayCommand]
    private void OpenProgramsPage() => OpenPrograms();

    [RelayCommand]
    private void OpenStoragePage() => OpenStorage();

    [RelayCommand]
    private void OpenDownloads()
    {
        if (_downloads is { } folder) OpenFolder(folder);
    }

    /// <summary>A look into the Recycle Bin or the previous Windows before ticking it.</summary>
    [RelayCommand]
    private void Look(CleanupRow row)
    {
        if (row.Category.RemovedByWindows) OpenFolder(row.Category.Roots[0]);
        else Open("shell:RecycleBinFolder", row.Title);
    }

    private void OpenFolder(string folder)
    {
        if (DeElevatedLauncher.ExplorerArguments(folder, Directory.Exists(folder) ? DeElevatedLauncher.ItemKind.Folder : DeElevatedLauncher.ItemKind.Missing, openFolder: true) is { } arguments)
            Open(arguments, folder);
        else Owner.ShowResult(Loc.Instance.Format("Explorer_Missing", folder), Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }

    private void Open(string arguments, string name)
    {
        if (!OpenAsUser(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), arguments))
            Owner.ShowResult(Loc.Instance.Format("Explorer_Failed", name), Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }
}
