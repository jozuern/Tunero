using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;
using Optimizer.Core.Media;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>A change the first sign-in applies besides the profile's.</summary>
/// <param name="change">Its id, with a number of the user's own where it has one (<see cref="MediaChoices.ChangeOf"/>).</param>
public sealed class MediaChangeRow(string change, string lang, bool isChecked) : MediaPickRow(change, TitleOf(change, lang), "", null, isChecked)
{
    /// <summary>"Ask before opening many files: 60 files".</summary>
    internal static string TitleOf(string change, string lang)
    {
        if (MediaChoices.ChangeOf(change) is not { } c || TweakCatalog.Current.Get(c.TweakId) is not { } t) return change;
        return c.Value is { } number ? $"{ChangeRunner.TitleOf(t, lang)}: {t.Value!.Text(lang, number)}" : ChangeRunner.TitleOf(t, lang);
    }
}

/// <summary>
/// The user's own changes for the media, from this PC or from an exported changes file, and the apps installed here for the
/// Install apps card. Only ids go on, some with a number: of the file nothing but names of catalog tweaks and the numbers they allow is taken, and only of those that need no
/// confirmation (<see cref="MediaChoices.CanCarry"/>), since nobody is asked at the first sign-in.
/// </summary>
public sealed partial class InstallMediaViewModel
{
    /// <summary>The copied Tunero applies the ticked changes at the first sign-in (off when the page opens).</summary>
    [ObservableProperty] private bool _applyOwnChanges;

    /// <summary>The changes to choose from, as one group with a check box for all; null until some were taken over.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOwnChanges))]
    private MediaAppGroup? _ownChanges;

    public bool HasOwnChanges => OwnChanges is not null;

    /// <summary>Where the list is from, and how many changes of the source stay out.</summary>
    [ObservableProperty] private string? _ownChangesText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TakeOwnChangesCommand), nameof(LoadOwnChangesCommand), nameof(TickInstalledCommand))]
    private bool _isReadingOwn;

    partial void OnApplyOwnChangesChanged(bool value) => Changed();

    /// <summary>On only while the changes go on the media, like <see cref="InstallAppsSwitch"/>.</summary>
    public bool OwnChangesSwitch
    {
        get => ApplyOwnChanges && CanInstallApps;
        set
        {
            ApplyOwnChanges = value;
            // Turning it on without a list means "the ones from here": what else could it take?
            if (value && OwnChanges is null && TakeOwnChangesCommand.CanExecute(null)) TakeOwnChangesCommand.Execute(null);
        }
    }

    /// <summary>"Changes: 12"; null while the switch is off.</summary>
    public string? OwnChangesSummary => OwnChangesSwitch ? Loc.Instance.Format("Media_OwnSummary", OwnChangeIds().Count) : null;

    /// <summary>The ticked ids, for <see cref="Choices"/>.</summary>
    private List<string> OwnChangeIds() => OwnChanges?.Rows.Where(r => r.IsChecked).Select(r => r.Key).ToList() ?? [];

    private bool CanReadOwn => !IsReadingOwn;

    /// <summary>What Tunero changed on this PC.</summary>
    [RelayCommand(CanExecute = nameof(CanReadOwn))]
    private async Task TakeOwnChangesAsync()
    {
        IsReadingOwn = true;
        try
        {
            var system = _system;
            var ids = await Task.Run(system.OwnChanges);
            if (ids.Count == 0)
            {
                // Without a list there is nothing the switch could stand for.
                if (OwnChanges is null) ApplyOwnChanges = false;
                SayOwn(Loc.Instance["Media_OwnNoneHere"]);
            }
            else TakeOwn(ids, "Media_OwnFromHere", null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("media", $"the changes of this PC could not be read: {ex.Message}");
            SayOwn(Loc.Instance.Format("Result_Error", ex.Message));
        }
        finally
        {
            IsReadingOwn = false;
        }
    }

    /// <summary>The changes of an exported file, those that were set without Tunero on that PC included.</summary>
    [RelayCommand(CanExecute = nameof(CanReadOwn))]
    private async Task LoadOwnChangesAsync()
    {
        if (_dialogs.PickOpenFile(Loc.Instance["Transfer_FileType"], ChangeTransfer.ImportPattern) is not { } path) return;
        IsReadingOwn = true;
        try
        {
            if (await ChangeTransfer.ReadFileAsync(path) is not { } file) SayOwn(Loc.Instance["Transfer_Invalid"]);
            else TakeOwn(MediaChoices.EntriesOf(file), "Media_OwnFromFile", Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SayOwn(Loc.Instance.Format("Result_Error", ex.Message));
        }
        finally
        {
            IsReadingOwn = false;
        }
    }

    private void TakeOwn(IEnumerable<string> from, string source, string? name)
    {
        var ids = from.Distinct(StringComparer.Ordinal).ToList();
        var taken = ids.Where(MediaChoices.CanCarry).ToList();
        SetOwnChanges(taken);
        ApplyOwnChanges = taken.Count > 0;
        var text = name is null ? Loc.Instance.Format(source, taken.Count) : Loc.Instance.Format(source, taken.Count, name);
        if (ids.Count > taken.Count) text += " " + Loc.Instance.Format("Media_OwnLeftOut", ids.Count - taken.Count);
        SayOwn(text);
        Changed();
    }

    private void SayOwn(string text)
    {
        OwnChangesText = text;
        Announcer.Say(text);
    }

    /// <summary>The list with every one of <paramref name="ids"/> ticked; without any there is no list.</summary>
    private void SetOwnChanges(IReadOnlyCollection<string> ids)
    {
        var lang = Lang;
        var rows = ids.Where(MediaChoices.CanCarry).Select(c => new MediaChangeRow(c, lang, true)).OrderBy(r => r.Title, StringComparer.CurrentCulture).ToList();
        foreach (var row in rows)
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MediaPickRow.IsChecked)) OwnChangesPicked();
            };
        OwnChanges = rows.Count > 0 ? new MediaAppGroup("own", Loc.Instance["Media_OwnList"], rows) : null;
    }

    private void OwnChangesPicked()
    {
        OnPropertyChanged(nameof(OwnChangesSummary));
        NotifySummary();
    }

    // ---- the apps installed here ----

    /// <summary>What "Tick what is installed here" found; null before it ran.</summary>
    [ObservableProperty] private string? _installedText;

    /// <summary>Ticks the apps of the list that this PC has; ticks that were set stay.</summary>
    [RelayCommand(CanExecute = nameof(CanReadOwn))]
    private async Task TickInstalledAsync()
    {
        IsReadingOwn = true;
        InstalledText = Loc.Instance["Transfer_ReadingPrograms"];
        try
        {
            var installed = await _system.InstalledApps();
            var here = InstallRows.Where(r => installed.Contains(r.Key)).ToList();
            foreach (var row in here) row.IsChecked = true;
            if (here.Count > 0) InstallApps = true;
            foreach (var group in InstallGroups) group.IsExpanded |= group.Rows.Any(r => r.IsChecked);
            InstalledText = Loc.Instance.Format(here.Count > 0 ? "Media_InstalledTicked" : "Media_InstalledNone", here.Count);
        }
        finally
        {
            IsReadingOwn = false;
        }
        Announcer.Say(InstalledText);
    }
}
