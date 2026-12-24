using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core.Storage;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>A drive on the start of the Storage page: how full it is and, once analyzed, what is in it.</summary>
/// <param name="primary">The only drive: its Analyze is the page's main button.</param>
public sealed partial class DriveTile(DriveRow drive, bool primary = false) : ObservableObject
{
    public DriveRow Drive { get; } = drive;
    public string Root => Drive.Root;

    /// <summary>"C:"</summary>
    public string Name { get; } = drive.Root.TrimEnd('\\');

    /// <summary>The disk it is on: "Samsung SSD 990 PRO 1TB (SSD, NVMe)".</summary>
    [ObservableProperty] private string? _diskText;

    /// <summary>The running analysis reads this drive.</summary>
    [ObservableProperty] private bool _isReading;

    /// <summary>"Analyzed today at 14:05: 620 GB in 1,204,333 files"; null before.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult), nameof(NoResult), nameof(AnalyzeText), nameof(AnalyzeName), nameof(AnalyzeAppearance))]
    private string? _analyzedText;

    [ObservableProperty] private string? _largestText;
    [ObservableProperty] private string? _sinceText;

    public void SetResult(string analyzed, string? largest, string? since)
    {
        LargestText = largest;
        SinceText = since;
        AnalyzedText = analyzed;
    }

    public bool HasResult => AnalyzedText is not null;
    public bool NoResult => AnalyzedText is null;
    public string AnalyzeText => Loc.Instance[HasResult ? "Storage_AnalyzeAgain" : "Storage_Analyze"];
    public ControlAppearance AnalyzeAppearance => primary && NoResult ? ControlAppearance.Primary : ControlAppearance.Secondary;

    // The buttons of several tiles read the same: their names for screen readers and voice access end in the drive.
    public string AnalyzeName => $"{AnalyzeText} {Name}";
    public string ShowName { get; } = $"{Loc.Instance["Storage_ShowResult"]} {drive.Root.TrimEnd('\\')}";
    public string CloseName { get; } = $"{Loc.Instance["Storage_CloseResult"]} {drive.Root.TrimEnd('\\')}";

    // What screen readers announce for this item in a list.
    public override string ToString() => $"{Name} {Drive.SpaceText}";
}

/// <summary>A folder that grew or shrank since an earlier analysis.</summary>
/// <param name="Name">The folder, or what the row stands for when it is no folder.</param>
/// <param name="Path">Its full path; null for the changes in many places.</param>
/// <param name="Details">Its size then and now.</param>
/// <param name="ChangeText">"150 GB more"</param>
/// <param name="Share">The change against the largest one, 0 to 1, for the bar.</param>
/// <param name="Entry">The folder in the tree; -1 when it is gone.</param>
public sealed record GrownRow(string Name, string? Path, string Details, string ChangeText, bool Grew, double Share, int Entry)
{
    /// <summary>The folder is there to be shown in the folder list.</summary>
    public bool CanShow => Entry > 0;

    /// <summary>The button's name: every row has the same one on screen.</summary>
    public string ShowName => $"{Loc.Instance["Storage_GrownShow"]} {Path ?? Name}";

    // What screen readers announce for this item in a list.
    public override string ToString() => $"{Path ?? Name}, {ChangeText}";

    /// <param name="floor">Folders below this size are not in the earlier list, so a new one can have been smaller than that.</param>
    internal static GrownRow Of(GrowthRow r, string root, long floor, double share)
    {
        var l = Loc.Instance;
        string Size(long bytes) => CleanupViewModel.Size(bytes);
        var change = l.Format(r.Change > 0 ? "Storage_GrownMore" : "Storage_GrownLess", Size(Math.Abs(r.Change)));
        // The rest of the drive root is no folder of its own.
        if (r.Path.Length == 0) return new GrownRow(l["Storage_GrownElsewhere"], null, l["Storage_GrownElsewhereText"], change, r.Change > 0, share, -1);
        var details = r.Kind switch
        {
            GrowthKind.New => l.Format("Storage_GrownNew", Size(floor), Size(r.Now)),
            GrowthKind.Gone => l.Format("Storage_GrownGone", Size(r.Before)),
            GrowthKind.Rest => l["Storage_GrownRest"],
            _ => l.Format("Storage_GrownChanged", Size(r.Before), Size(r.Now)),
        };
        return new GrownRow(System.IO.Path.GetFileName(r.Path), System.IO.Path.Combine(root, r.Path), details, change, r.Change > 0, share, r.Entry);
    }
}
