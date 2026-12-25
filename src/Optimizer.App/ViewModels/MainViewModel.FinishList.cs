using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>A step of a short list on Changes: what to do, whether the scan sees it done, and the button that leads there.</summary>
/// <param name="Number">Null: no step of the list, but what to do instead of it.</param>
/// <param name="Done">Null: only the user knows (the drivers, a backup).</param>
public sealed record ListStep(int? Number, string Text, bool? Done = null)
{
    public string? Detail { get; init; }
    public string? ActionText { get; init; }
    public System.Windows.Input.ICommand? Action { get; init; }
    public object? Parameter { get; init; }

    public bool IsDone => Done == true;

    /// <summary>A step that is done needs no button any more.</summary>
    public bool ShowsAction => !IsDone && Action is not null;

    /// <summary>"Open the Overview: ...": several buttons of a list can have the same label.</summary>
    public string ActionName => $"{ActionText}: {Text}";

    // What screen readers announce for this item in a list.
    public override string ToString() => IsDone ? $"{Text}, {Loc.Instance["Finish_Done"]}" : Text;
}

/// <summary>
/// Two short lists on Changes. After an import: what is left on this PC, read from the last scan, there until the user closes
/// it, so also after the restart that some changes need. And before the PC goes to somebody else: what to keep, and the way to
/// Windows' own reset. Neither starts anything by itself.
/// </summary>
public sealed partial class MainViewModel
{
    [ObservableProperty] private IReadOnlyList<ListStep> _finishSteps = [];

    public bool HasFinishList => FinishSteps.Count > 0;

    /// <summary>--changes-demo finish: shown without an import, and not remembered.</summary>
    private bool _finishDemo;

    /// <summary>What the list is for, or that nothing the scan can see is left.</summary>
    public string FinishText => Loc.Instance[FinishSteps.Any(s => s.Done == false) ? "Finish_Text" : "Finish_AllDone"];

    /// <summary>Opens the folded cards about other PCs (--changes-demo moving, for screenshots).</summary>
    [ObservableProperty] private bool _expandMoving;

    internal void ShowFinishList()
    {
        _settings.FinishListShown = true;
        _settings.Save();
        BuildFinishList();
    }

    [RelayCommand]
    private void CloseFinishList()
    {
        _finishDemo = false;
        _settings.FinishListShown = false;
        _settings.Save();
        BuildFinishList();
    }

    private void BuildFinishList()
    {
        FinishSteps = (_settings.FinishListShown || _finishDemo) && Profile is not null ? Steps() : [];
        OnPropertyChanged(nameof(HasFinishList));
        OnPropertyChanged(nameof(FinishText));

        IReadOnlyList<ListStep> Steps()
        {
            var waiting = _state.TweakStates.Concat(_state.DeviceStates).Count(s => s.State is TweakState.PendingRestart or TweakState.UndoPendingRestart);
            var recommended = _state.Plan.Items.Count;
            ListStep Counted(int number, int left, string open, string done) => new(number, left > 0 ? Loc.Instance.Format(open, left) : Loc.Instance[done], left == 0);
            return
            [
                Counted(1, waiting, "Finish_Restart", "Finish_NoRestart") with { ActionText = Loc.Instance["Restart_Now"], Action = RestartWindowsCommand },
                new(2, Loc.Instance["Finish_Drivers"]) { ActionText = Loc.Instance["Finish_OpenApps"], Action = OpenPageCommand, Parameter = Page.Apps },
                Counted(3, Numbers.Problems.Count, "Finish_Problems", "Finish_NoProblems") with { ActionText = Loc.Instance["Finish_OpenOverview"], Action = OpenPageCommand, Parameter = Page.Overview },
                Counted(4, recommended, "Finish_Recommended", "Finish_NoRecommended") with { ActionText = Loc.Instance["Finish_OpenOverview"], Action = OpenPageCommand, Parameter = Page.Overview },
            ];
        }
    }

    /// <summary>Windows' own page with the reset, and Microsoft's list of the devices of an account.</summary>
    private const string ResetSettings = "ms-settings:recovery";
    private const string AccountDevices = "https://account.microsoft.com/devices";

    /// <summary>
    /// The page only: which files go, and whether the drive is cleaned, is Windows' own question. The address is fixed here and
    /// not a parameter, so <see cref="OpenLinkCommand"/> keeps to web and Store links.
    /// </summary>
    [RelayCommand]
    private void OpenWindowsReset()
    {
        if (!_system.Launch.OpenAsUser(ResetSettings, null, _services.Elevation)) ShowResult(Loc.Instance.Format("Result_Error", ResetSettings), Wpf.Ui.Controls.InfoBarSeverity.Error);
    }

    /// <summary>What to do before this PC goes to somebody else; the order is Microsoft's: keep, reset, remove from the account.</summary>
    public IReadOnlyList<ListStep> PassOnSteps =>
    [
        new(1, Loc.Instance["PassOn_Export"]) { Detail = Loc.Instance["PassOn_ExportHint"], ActionText = Loc.Instance["Changes_Export"], Action = ExportChangesCommand },
        new(2, Loc.Instance["PassOn_Files"]) { Detail = Loc.Instance["PassOn_FilesHint"], ActionText = Loc.Instance["PassOn_OpenStorage"], Action = OpenPageCommand, Parameter = Page.Storage },
        new(3, Loc.Instance["PassOn_Reset"]) { Detail = Loc.Instance["PassOn_ResetHint"], ActionText = Loc.Instance["PassOn_OpenReset"], Action = OpenWindowsResetCommand },
        new(4, Loc.Instance["PassOn_Account"]) { Detail = Loc.Instance["PassOn_AccountHint"], ActionText = Loc.Instance["PassOn_OpenDevices"], Action = OpenLinkCommand, Parameter = AccountDevices },
        new(null, Loc.Instance["PassOn_Keep"]) { Detail = Loc.Instance["PassOn_KeepHint"] },
    ];
}
