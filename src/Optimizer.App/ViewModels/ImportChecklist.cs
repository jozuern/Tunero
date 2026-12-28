using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Power;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>One entry of a changes file with its tick. <paramref name="item"/> is what the import gets when it is ticked.</summary>
public sealed class ImportRow(string key, string title, string text, bool isChecked, object item) : MediaPickRow(key, title, text, null, isChecked)
{
    public object Item { get; } = item;
}

/// <summary>An entry of the file the import leaves out, with the reason.</summary>
public sealed record SkippedRow(string Title, string Reason)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => $"{Title}: {Reason}";
}

/// <summary>A group of the checklist: a heading, what it means, and its rows.</summary>
public sealed class ImportGroup(string key, string title, string? hint, IReadOnlyList<ImportRow> rows)
{
    /// <summary>The rows with the check box for all of them.</summary>
    public MediaAppGroup Picks { get; } = new(key, title, rows) { IsExpanded = true };

    public string Title { get; } = title;
    public string? Hint { get; } = hint;

    public override string ToString() => Title;
}

/// <summary>
/// What an import offers before anything happens: every entry of the file that this PC can take, as a check list, and what is
/// left out by name. Changes that apply together are ticked; the ones with a confirmation of their own (previews, Expert,
/// anti-cheat) and programs Tunero has not reviewed stand apart and are not.
/// </summary>
public sealed class ImportChecklist : ObservableObject
{
    private readonly ImportPlan _plan;

    public ImportChecklist(ImportPlan plan, DateTimeOffset? created, bool expertMode)
    {
        _plan = plan;
        var lang = Loc.Instance.Language;
        // An older file holds no date of its own worth showing; a foreign one can hold any.
        Intro = created is { Year: >= 2024 } from ? Loc.Instance.Format("Import_IntroFrom", DateText.Date(from.LocalDateTime)) : Loc.Instance["Import_Intro"];
        var groups = new List<ImportGroup>();
        void Add(string key, string title, string? hint, IEnumerable<ImportRow> rows)
        {
            if (rows.ToList() is { Count: > 0 } list) groups.Add(new ImportGroup(key, Loc.Instance[title], hint is null ? null : Loc.Instance[hint], list));
        }
        ImportRow Change(TweakDefinition t, string text, bool ticked) => new(t.Id, ChangeRunner.TitleOf(t, lang), text, ticked, t);
        if (plan.Profile is { } profile)
            Add("profile", "Import_Profile", "Import_ProfileHint", [new ImportRow(profile.Id, ProfileNames.Of(profile), Loc.Instance[$"ProfileDesc_{profile.Id}"], true, profile)]);
        Add("changes", "Import_Changes", null, plan.Together.Where(t => !plan.Existing.Contains(t.Id) && !IsPower(t)).Select(t => Change(t, "", true)));
        Add("existing", "Import_Existing", "Import_ExistingHint", plan.Together.Where(t => plan.Existing.Contains(t.Id)).Select(t => Change(t, "", true)));
        Add("power", "Import_Power", "Import_PowerHint", plan.Together.Where(IsPower).Select(t => Change(t, ValueText(t, plan.Power), true)));
        Add("own", "Import_Own", "Import_OwnHint", plan.OneByOne.Select(t => Change(t, WhyApart(t, expertMode, lang), false)));
        Add("install", "Import_Install", "Import_InstallHint", plan.Install.Where(a => a.Reviewed).Select(a => new ImportRow(a.App.Id, a.App.Name, lang == "de" ? a.App.De : a.App.En, true, a)));
        Add("unreviewed", "Import_Unreviewed", "Import_UnreviewedHint", plan.Install.Where(a => !a.Reviewed).Select(a => new ImportRow(a.App.Id, a.App.Name, "", false, a)));
        Add("remove", "Import_Remove", "Import_RemoveHint", plan.Apps.Select(a => new ImportRow(a.Entry.Name, a.Entry.Label(lang), a.Entry.Name, true, a)));
        Groups = groups;
        Skipped = plan.Skipped.Select(s => new SkippedRow(TitleOf(s, lang), ReasonOf(s, lang))).ToList();
        SkippedTitle = Loc.Instance.Format("Import_Skipped", Skipped.Count);
        foreach (var row in Rows)
            row.PropertyChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(CountText));
                OnPropertyChanged(nameof(CanContinue));
            };
    }

    public string Intro { get; }
    public IReadOnlyList<ImportGroup> Groups { get; }
    public IReadOnlyList<SkippedRow> Skipped { get; }
    public string SkippedTitle { get; }
    public bool HasSkipped => Skipped.Count > 0;

    /// <summary>The file has nothing left for this PC: the window then only says what was left out and why.</summary>
    public bool IsEmpty => Groups.Count == 0;

    public IEnumerable<MediaPickRow> Rows => Groups.SelectMany(g => g.Picks.Rows);

    public string CountText => IsEmpty ? "" : Loc.Instance.Format("Import_Count", Rows.Count(r => r.IsChecked), Rows.Count());

    public bool CanContinue => Rows.Any(r => r.IsChecked);

    /// <summary>The plan with only what is ticked.</summary>
    public ImportPlan Chosen()
    {
        var ticked = Rows.OfType<ImportRow>().Where(r => r.IsChecked).Select(r => r.Item).ToHashSet(ReferenceEqualityComparer.Instance);
        return _plan with
        {
            Together = [.. _plan.Together.Where(ticked.Contains)],
            OneByOne = [.. _plan.OneByOne.Where(ticked.Contains)],
            Apps = [.. _plan.Apps.Where(ticked.Contains)],
            Install = [.. _plan.Install.Where(ticked.Contains)],
            Profile = _plan.Profile is { } profile && ticked.Contains(profile) ? profile : null,
        };
    }

    private static bool IsPower(TweakDefinition t) => PowerSettings.IsOwn(t.Id);

    /// <summary>The value a power plan setting gets and the one it has: its name alone does not say what the file brings.</summary>
    private static string ValueText(TweakDefinition t, PowerPlan? plan)
    {
        if (plan is null || PowerSettings.TextsOf(plan, t, PowerSettingRow.TextOf) is not { } texts) return "";
        return texts.Now is { } now ? Loc.Instance.Format("Import_PowerValue", texts.New, now) : texts.New;
    }

    /// <summary>Why the change has a confirmation of its own: the tags its row on the Tweaks page has.</summary>
    private static string WhyApart(TweakDefinition t, bool expertMode, string lang)
    {
        var preview = Labels.Current.Get(lang, "badge.preview");
        // A power plan setting with a consequence people do not expect: that sentence is the reason.
        if (PowerSettings.CautionsOf(t) is [var caution, ..]) return Labels.Current.Get(lang, caution.TextKey);
        var why = string.Join(", ", TweakItemViewModel.BadgesFor(t, Labels.Current, lang).Where(b => b.Caution || b.Text == preview).Select(b => b.Text));
        return t.EffectiveRisk == Risk.Expert && !expertMode ? string.Join(". ", new[] { why, Loc.Instance["Import_ExpertOff"] }.Where(s => s.Length > 0)) : why;
    }

    internal static string TitleOf(SkippedEntry s, string lang) =>
        s.Tweak is { } t ? ChangeRunner.TitleOf(t, lang)
        : s.Part == TransferPart.Profile && CatalogData.Current.Profiles.Profiles.FirstOrDefault(p => p.Id == s.Name) is { } profile ? ProfileNames.Of(profile)
        : s.Name;

    internal static string ReasonOf(SkippedEntry s, string lang) => s.Reason switch
    {
        SkipReason.NotForThisPc when s.WhyNot is { } why and not NotApplicableReason.Other => Labels.Current.Get(lang, $"notApplicable.{why}"),
        SkipReason.SetByPolicy => Labels.Current.Get(lang, TweakEngine.PolicyBlock),
        SkipReason.AlreadySet when s.Part == TransferPart.InstalledApp => Loc.Instance["Import_Why_Installed"],
        SkipReason.NotOnThisPc => Loc.Instance[s.Part == TransferPart.RemovedApp ? "Import_Why_NoApp" : s.Part == TransferPart.Service ? "Import_Why_NoService" : s.Part == TransferPart.PowerSetting ? "Import_Why_NoPowerSetting" : "Import_Why_NoEntry"],
        var reason => Loc.Instance[$"Import_Why_{reason}"],
    };
}
