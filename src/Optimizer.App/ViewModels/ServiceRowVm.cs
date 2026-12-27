using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

public sealed record StartOption(ServiceStart Start, string Text)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Text;

    public static StartOption Of(ServiceStart start, string lang) => new(start, Labels.Current.Get(lang, $"serviceStart.{start}"));
}

public sealed partial class ServiceRowVm : ObservableObject
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => DisplayName;

    private readonly IServiceStartPage _page;

    /// <param name="allowRisky">Expert mode is on: Windows' own services that are not protected can get every start type.</param>
    public ServiceRowVm(ServiceRow row, string lang, IServiceStartPage page, bool allowRisky = false)
    {
        _page = page;
        Row = row;
        var edit = row.EditWhen(allowRisky);
        CanEdit = edit == ServiceEdit.Full;
        // Why a protected service stays as it is, else what the catalog knows about it.
        Note = row.Protection?.Text(lang) ?? WithoutName(row.Note?.Text(lang), row.DisplayName);
        // A description that only repeats the name ("ChatGPT") adds nothing under it.
        Description = string.Equals(row.Description?.Trim(), row.DisplayName.Trim(), StringComparison.CurrentCultureIgnoreCase) ? null : row.Description;
        CanSetManual = edit == ServiceEdit.ManualOnly && row.Start != ServiceStart.Manual;
        // All four start types, the current one and Manual for a Windows service the app explains, or only the current one
        // (disabled, with a lock) when there is nothing to choose. Choosing goes through the confirmation.
        Options = CanEdit || CanSetManual ? row.Choices(allowRisky).Select(s => StartOption.Of(s, lang)).ToList() : [];
        LockTip = row.Protection is not null ? Note! : Loc.Instance[edit == ServiceEdit.ReadOnly ? "Svc_LockTipExpert" : "Svc_LockTipManual"];
        if (row.Start is { } current && Options.All(o => o.Start != current)) Options = [StartOption.Of(current, lang), .. Options];
        _selected = Options.FirstOrDefault(o => o.Start == row.Start);
        ChoiceNote = CanSetManual ? Loc.Instance["Start_OnlyManual"]
            : CanEdit && Options.All(o => o.Start != ServiceStart.AutomaticDelayed) ? Loc.Instance["Start_NoDelay"] : null;
    }

    /// <summary>
    /// The catalog's note without the service's name in front: the notes start with the English or German name
    /// ("Bluetooth-Unterstützungsdienst: für Bluetooth-Controller"), which the row's title already shows when Windows has
    /// the app's language. The names are compared without case, spaces and hyphens, since the catalog and Windows do not
    /// always write them alike ("Xbox Live-Authentifizierungs-Manager", "Xbox Live Authentifizierungs-Manager"). The rest
    /// starts with a capital letter, as the note's own sentences do.
    /// </summary>
    internal static string? WithoutName(string? note, string displayName)
    {
        var name = Plain(displayName);
        if (note is null || name.Length == 0) return note;
        for (var colon = note.IndexOf(':'); colon > 0; colon = note.IndexOf(':', colon + 1))
        {
            if (Plain(note[..colon]) != name) continue;
            var rest = note[(colon + 1)..].TrimStart();
            return rest.Length == 0 ? note : char.ToUpper(rest[0], System.Globalization.CultureInfo.CurrentCulture) + rest[1..];
        }
        return note;

        static string Plain(string s) =>
            new(s.Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '‐' && c != '‑').Select(char.ToLowerInvariant).ToArray());
    }

    public ServiceRow Row { get; }

    /// <summary>The program's own icon; most of Windows' services run in a shared host without one and keep the neutral symbol.</summary>
    public IconFile? Icon => IconFile.Of(Row.File);

    public string Name => Row.Name;
    public string DisplayName => Row.DisplayName;
    public string? Description { get; }
    public string? Note { get; }

    /// <summary>What the choice leaves out, and why; null when every start type is there or none.</summary>
    public string? ChoiceNote { get; }

    public IReadOnlyList<StartOption> Options { get; }
    public bool CanEdit { get; }

    /// <summary>A Windows service the app explains: the only change offered is Manual.</summary>
    public bool CanSetManual { get; }

    /// <summary>Nothing to choose: the start type in a disabled combo box with a lock, and why in its tooltip.</summary>
    public bool IsLocked => !CanEdit && !CanSetManual;

    public bool CanChoose => !IsLocked;

    public string LockTip { get; }

    /// <summary>"Start type of Print Spooler": what a screen reader says for the combo box.</summary>
    public string StartTypeLabel => Loc.Instance.Format("Svc_StartTypeName", DisplayName);

    private StartOption? _selected;

    /// <summary>The start type in the box; choosing another one asks and writes it.</summary>
    public StartOption? Selected
    {
        get => _selected;
        set
        {
            // The box says "nothing" for a moment when it gets another service's list.
            if (value is null || value == _selected) return;
            var before = _selected;
            _selected = value;
            OnPropertyChanged();
            if (value.Start != Row.Start) ChangeAsync(before, value).Forget("service start type");
        }
    }

    private async Task ChangeAsync(StartOption? oldValue, StartOption newValue)
    {
        // Not inside the combo box's selection change: the confirmation dialog opens from here, and setting the selection
        // back after a cancel would otherwise happen while the combo box is still changing it.
        await Task.Yield();
        var written = false;
        try
        {
            written = await _page.ChangeStartAsync(this, newValue.Start);
        }
        finally
        {
            // Cancelled or failed (also by an exception): show the real start type again, not one that was never written.
            if (!written)
            {
                _selected = oldValue;
                OnPropertyChanged(nameof(Selected));
            }
        }
    }
}
