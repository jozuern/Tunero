using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Logging;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>What changes still wait for (a restart, the next sign-in), by name and with a button, and what no undo brings back.</summary>
public sealed partial class MainViewModel
{
    /// <summary>From this many on, the bar names the first ones and says how many there are besides.</summary>
    private const int NamedWaiting = 4;

    /// <summary>Under another account than the one signed in, a sign-out from here would not end the session of the changes.</summary>
    private bool CanSignOut => !_services.Elevation.UserMismatch && !_services.Elevation.SessionUserUnresolved;

    /// <summary>The button of the banner about changes that wait for the next sign-in. It asks first: every open program closes, Tunero too.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private void SignOut()
    {
        if (!_dialogs.Ask(Loc.Instance["SignOut_Title"], Loc.Instance["SignOut_Text"], Loc.Instance["SignOut_Now"])) return;
        try
        {
            Log.Info("ui", "sign-out asked for");
            _system.SignOut();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.IOException)
        {
            Log.Error("ui", "the sign-out did not start", ex);
            ShowResult(Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
        }
    }

    private bool _signInWaitsRead;

    /// <summary>Once per start: what an earlier window changed since the sign-in still waits for the next one.</summary>
    private void NoteSignInWaits()
    {
        if (_signInWaitsRead) return;
        _signInWaitsRead = true;
        if (_state.ChangedBefore is { Count: > 0 } changes && _system.SignedInAt() is { } at) Runner.TakeSignInWaits(Core.Tweaks.SignInWaits.Since(at, changes));
    }

    /// <summary>What waits, by what it waits for: a change that takes effect then, and one that was undone and is gone only then.</summary>
    private string WaitingText(string onKey, IReadOnlyList<TweakDefinition> on, string undoneKey, IReadOnlyList<TweakDefinition> undone) =>
        string.Join(" ", new[] { (Key: onKey, Tweaks: on), (Key: undoneKey, Tweaks: undone) }.Where(w => w.Tweaks.Count > 0).Select(w => Loc.Instance.Format(w.Key, WaitingNames(w.Tweaks))));

    private Banner SignOutBanner()
    {
        var banner = new Banner(WaitingText("Banner_SignOut", Runner.WaitingForSignIn(undone: false), "Banner_SignOutUndone", Runner.WaitingForSignIn(undone: true)), true);
        return CanSignOut ? banner with { ActionText = Loc.Instance["SignOut_Now"], Action = SignOutCommand, ActionIcon = SymbolRegular.SignOut20 } : banner;
    }

    private string WaitingNames(IReadOnlyList<TweakDefinition> tweaks)
    {
        var names = string.Join(", ", tweaks.Take(NamedWaiting).Select(Runner.ShownTitle));
        return tweaks.Count > NamedWaiting ? Loc.Instance.Format("Activity_AndMore", names, tweaks.Count - NamedWaiting) : names;
    }

    /// <summary>The apps Tunero removed, without those the Apps page has seen installed again.</summary>
    private IReadOnlyList<string> AppsGone()
    {
        var known = _catalog.Appx.Apps;
        return new Core.Debloat.DebloatService(_services.Context.Processes, AppServices.DataFolder).Removed()
            .DistinctBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Where(r => !Debloat.CameBack.Contains(r.Name, StringComparer.OrdinalIgnoreCase))
            .Select(r => known.FirstOrDefault(k => k.Matches(r.Name))?.Label(Loc.Instance.Language) ?? r.Name).ToList();
    }
}
