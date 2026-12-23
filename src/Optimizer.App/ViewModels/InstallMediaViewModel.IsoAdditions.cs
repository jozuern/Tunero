using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core.Media;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public sealed partial class InstallMediaViewModel
{
    // ---- what the own ISO adds to Windows ----

    /// <summary>
    /// The scripts the own ISO adds stay on the media. Off for every ISO that is read, also one the choices of the last
    /// build bring back: agreeing to run a script is said for one file on one day.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LeaveOutIsoScripts))]
    private bool _keepIsoScripts;

    partial void OnKeepIsoScriptsChanged(bool value) => Changed();

    /// <summary>The tick box: leave the scripts out.</summary>
    public bool LeaveOutIsoScripts
    {
        get => !KeepIsoScripts;
        set => KeepIsoScripts = !value;
    }

    /// <summary>The files the own ISO adds, scripts first; none for the download, and before the ISO was read.</summary>
    private IReadOnlyList<IsoAddition> IsoAdds => !UseDownload && _isoInfo?.Additions is { } adds ? adds : [];

    /// <summary>One quiet line when there is nothing to list.</summary>
    public string? IsoAddsNone => !UseDownload && _isoInfo is { Additions.Count: 0 } ? Loc.Instance["Media_AddsNone"] : null;

    /// <summary>"The ISO adds 12 files of its own to the new Windows", or that they could not be listed; null when there are none.</summary>
    public string? IsoAddsNote => UseDownload || _isoInfo is not { } info ? null
        : info.Additions is not { } adds ? Loc.Instance["Media_AddsUnread"]
        : adds.Count switch
        {
            0 => null,
            1 => Loc.Instance["Media_AddsOne"],
            _ => Loc.Instance.Format("Media_AddsMany", adds.Count),
        };

    public InfoBarSeverity IsoAddsSeverity => HasIsoScripts || _isoInfo is { Additions: null } ? InfoBarSeverity.Warning : InfoBarSeverity.Informational;

    public bool HasIsoScripts => IsoAdds.Any(a => a.IsScript);

    /// <summary>Where each script ends up on the new PC, a line each.</summary>
    public string? IsoScripts => InstallMediaSummary.Targets(IsoAdds.Where(a => a.IsScript), "\n");

    public string? IsoOtherFiles => InstallMediaSummary.Targets(IsoAdds.Where(a => !a.IsScript), "\n");

    private void NotifyIsoAdditions()
    {
        OnPropertyChanged(nameof(IsoAddsNone));
        OnPropertyChanged(nameof(IsoAddsNote));
        OnPropertyChanged(nameof(IsoAddsSeverity));
        OnPropertyChanged(nameof(HasIsoScripts));
        OnPropertyChanged(nameof(IsoScripts));
        OnPropertyChanged(nameof(IsoOtherFiles));
    }
}
