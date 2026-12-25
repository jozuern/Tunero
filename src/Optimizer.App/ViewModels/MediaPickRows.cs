using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Debloat;

namespace Optimizer.App.ViewModels;

/// <summary>A row with a tick on the page: an app to remove, an app nobody reviewed, or an app to install.</summary>
public abstract partial class MediaPickRow(string key, string title, string text, string? note, bool isChecked) : ObservableObject
{
    /// <summary>The package name or the app catalog id.</summary>
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Text { get; } = text;
    public string? Note { get; } = note;

    [ObservableProperty] private bool _isChecked = isChecked;

    /// <summary>False: the row is listed for its reason and cannot be ticked.</summary>
    public virtual bool CanTick => true;

    // What screen readers announce for this item in a list.
    public override string ToString() => Title;
}

/// <summary>An app of the reviewed list (appx.json) with its tick for the media.</summary>
public sealed class MediaAppRow(AppxEntry entry, string lang, bool isChecked)
    // Whether the Microsoft Store still offers the app (as on Debloat).
    : MediaPickRow(entry.Name, entry.Label(lang), entry.Text(lang), Loc.Instance[entry.CanReinstall ? "Media_AppStore" : "Media_AppNoStore"], isChecked)
{
    public AppxEntry Entry { get; } = entry;
}

/// <summary>An app of the own ISO's image that the reviewed list does not cover (Expert): only its package name is known.</summary>
public sealed class MediaUnreviewedRow(string name, bool isChecked) : MediaPickRow(name, name, Loc.Instance["Media_UnreviewedRow"], null, isChecked);

/// <summary>A machine-wide app of the app catalog that the first sign-in installs.</summary>
public sealed class MediaInstallRow(Optimizer.Core.Apps.AppEntry app, string lang, bool isChecked) : MediaPickRow(app.Id, app.Name, app.Text(lang), app.Id, isChecked)
{
    public Optimizer.Core.Apps.AppEntry App { get; } = app;
}

/// <summary>One group of a list of rows (the reviewed list as on Debloat, the app catalog by category).</summary>
public sealed partial class MediaAppGroup : ObservableObject
{
    public MediaAppGroup(string key, string title, IReadOnlyList<MediaPickRow> rows)
    {
        Key = key;
        Title = title;
        Rows = rows;
        _isExpanded = key == "consumer";
        foreach (var row in rows)
            row.PropertyChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(Summary));
                OnPropertyChanged(nameof(AllChecked));
            };
    }

    public string Key { get; }
    public string Title { get; }
    public IReadOnlyList<MediaPickRow> Rows { get; }

    [ObservableProperty] private bool _isExpanded;

    private IEnumerable<MediaPickRow> Choosable => Rows.Where(r => r.CanTick);

    /// <summary>"3 of 18 chosen".</summary>
    public string Summary => Loc.Instance.Format("Media_AppsChosen", Rows.Count(r => r.IsChecked), Rows.Count);

    /// <summary>
    /// The group's check box: all ticked, none, or some (null); a click ticks all, the next one none. A two-state check box
    /// turns a click (or a screen reader's toggle) on the mixed state into false, which ticks all here: a group that opens
    /// with some ticked is not cleared. Code that means "none" with some ticked unticks the rows.
    /// </summary>
    public bool? AllChecked
    {
        get => Choosable.All(r => r.IsChecked) ? true : Choosable.Any(r => r.IsChecked) ? null : false;
        set
        {
            var tick = value == true || (value == false && AllChecked is null);
            foreach (var row in Choosable) row.IsChecked = tick;
        }
    }

    public string AllCheckedLabel => Loc.Instance.Format("Media_AppsGroupAll", Title);

    public override string ToString() => Title;
}
