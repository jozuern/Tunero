using System.Globalization;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Actions;
using Optimizer.Core.Media;
using Optimizer.Core.Platform;

namespace Optimizer.App.ViewModels;

/// <summary>
/// What the install media page says about its choices in two places: the bar that stays at the bottom of the page (its
/// image line <see cref="Bar"/> and its changes line <see cref="BarChanges"/>) and the review before the build
/// (<see cref="Review"/>). Pure text from <see cref="MediaChoices"/>; nothing is read from this PC. A new choice adds one
/// part to the changes line and one line to the review.
/// </summary>
internal static class InstallMediaSummary
{
    private static Loc T => Loc.Instance;

    /// <summary>The image: "Windows 11 Pro 26300.9711, language German (Germany)". The space it needs is the caption below it.</summary>
    public static string Bar(MediaChoices c, string editionTitle, string? build)
    {
        var parts = new List<string> { EditionText(editionTitle, build) };
        if (LanguageName(c) is { } language) parts.Add(T.Format("Media_Summary_Language", language));
        return string.Join(", ", parts);
    }

    /// <summary>What goes into the image: "Apps to remove: 18, account Anna, profile Office"; null when nothing does.</summary>
    public static string? BarChanges(MediaChoices c, bool appsUpTo = false) => BarChangeParts(c, appsUpTo) is { Count: > 0 } parts ? string.Join(", ", parts) : null;

    /// <summary>
    /// The parts of <see cref="BarChanges"/> one by one: the page sets each on its own, so a line breaks between two parts
    /// and never inside one ("apps to install: 2"). The line reads as one sentence: the Media_Summary_ texts are written as
    /// they continue it after a comma (lower case in English, and in German unless the part starts with a noun), and the
    /// first part starts with a capital. With <paramref name="appsUpTo"/> nobody knows yet which of the ticked apps the
    /// image holds: their number is the most it can be.
    /// </summary>
    public static IReadOnlyList<string> BarChangeParts(MediaChoices c, bool appsUpTo = false)
    {
        var parts = new List<string>();
        if (c.RemoveApps.Count > 0) parts.Add(T.Format(appsUpTo ? "Media_Summary_AppsUpTo" : "Media_Summary_Apps", c.RemoveApps.Count));
        if (c.RemoveUnreviewed.Count > 0) parts.Add(T.Format("Media_Summary_Unreviewed", c.RemoveUnreviewed.Count));
        if (c.SkipSetup && c.AccountName?.Trim() is { Length: > 0 } account) parts.Add(T.Format("Media_Summary_Account", account));
        if (c.Tunero is { } copy)
        {
            parts.Add(T.Format("Media_Summary_Profile", ProfileTitle(copy)));
            if (c.ApplyChanges.Count > 0) parts.Add(T.Format("Media_Summary_Own", c.ApplyChanges.Count));
            if (c.InstallApps.Count > 0) parts.Add(T.Format("Media_Summary_Install", c.InstallApps.Count));
        }
        if (c.Compression == MediaCompression.Recovery) parts.Add(T["Media_Summary_Smaller"]);
        if (c.AllowUnsupported) parts.Add(T["Media_Summary_Unsupported"]);
        if (c.Settings.AllowUnsupportedUpgrades) parts.Add(T["Media_Summary_Upgrades"]);
        if (c.Settings.NoReservedStorage) parts.Add(T["Media_Summary_Reserved"]);
        if (c.KeepIsoScripts) parts.Add(T["Media_Summary_IsoScripts"]);
        if (parts.Count > 0) parts[0] = Capitalized(parts[0]);
        return parts;
    }

    /// <summary>"apps to remove: 18" at the start of the line: "Apps to remove: 18".</summary>
    private static string Capitalized(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.GetCultureInfo(T.Language)) + text[1..];

    /// <summary>
    /// The question before the build: the source and the output file, one line for every choice that is on, and the texts of
    /// the risky options that are on as warnings. The lines have no "now" value, only what goes into the ISO.
    /// <paramref name="keyboardTitle"/> is the chosen keyboard's name as the page lists it (the summary reads nothing from
    /// this PC, and the names come from its registry). <paramref name="replaces"/>: the output file exists and no save dialog
    /// asked about it. <paramref name="isoAdds"/>: the files the own ISO adds to Windows, named once more: which are left out
    /// and which stay. Null when nobody could list them.
    /// </summary>
    public static ConfirmRequest Review(MediaChoices c, string editionTitle, string? build, string? keyboardTitle = null, bool replaces = false,
        IReadOnlyList<IsoAddition>? isoAdds = null)
    {
        var source = c.Source.IsoPath ?? T["Media_Review_SourceDownload"];
        var changes = new List<ChangeLine> { Line(T["Media_Edition"], EditionText(editionTitle, build)) };
        if (LanguageName(c) is { } language) changes.Add(Line(T["Media_Language"], language));
        foreach (var (group, count) in AppGroups(c)) changes.Add(Line(T.Format("Media_Review_AppsGroup", group), count.ToString(CultureInfo.CurrentCulture)));
        if (c.SkipSetup)
        {
            changes.Add(Line(T["Media_SkipSetupTitle"], SetupText(c)));
            // The page passes the keyboard's name (from Windows' layout list); its code where it has none.
            if ((keyboardTitle ?? c.Keyboard) is { Length: > 0 } keyboard) changes.Add(Line(T["Media_Keyboard"], keyboard));
        }
        if (c.Tunero is { } copy)
        {
            changes.Add(Line(T["Media_ProfileTitle"], ProfileTitle(copy)));
            // By name: both came from somewhere else than this page, so the review is where they are read.
            if (c.ApplyChanges.Count > 0) changes.Add(Line(T["Media_OwnTitle"], string.Join(", ", c.ApplyChanges.Select(ChangeTitle))));
            if (c.InstallApps.Count > 0) changes.Add(Line(T["Media_InstallTitle"], string.Join(", ", c.InstallApps.Select(AppName))));
        }
        if (c.Compression == MediaCompression.Recovery) changes.Add(Line(T["Media_CompressionTitle"], T["Media_CompressionSmaller"]));
        var warnings = new List<string>();
        if (replaces) warnings.Add(T["Media_Review_Replaces"]);
        var scripts = Targets((isoAdds ?? []).Where(a => a.IsScript), ", ");
        if (scripts is not null && !c.KeepIsoScripts) changes.Add(Line(T["Media_Review_IsoOut"], scripts));
        if (Targets((isoAdds ?? []).Where(a => c.KeepIsoScripts || !a.IsScript), ", ") is { } stays) changes.Add(Line(T["Media_Review_IsoStays"], stays));
        if (c.KeepIsoScripts && (scripts is not null || isoAdds is null))
            warnings.Add(scripts is not null ? T.Format("Media_Review_IsoScripts", scripts) : T["Media_Review_IsoScriptsUnread"]);
        if (c.RemoveUnreviewed.Count > 0)
        {
            changes.Add(Line(T["Media_UnreviewedTitle"], T.Format("Media_AppsSummary", c.RemoveUnreviewed.Count)));
            warnings.Add(Warning("Unreviewed"));
        }
        if (c.Settings.NoReservedStorage)
        {
            changes.Add(Line(T["Media_ReservedTitle"], T["Feature_On"]));
            warnings.Add(Warning("Reserved"));
        }
        if (c.AllowUnsupported)
        {
            changes.Add(Line(T["Media_UnsupportedTitle"], T["Feature_On"]));
            warnings.Add(Warning("Unsupported"));
        }
        if (c.Settings.AllowUnsupportedUpgrades)
        {
            changes.Add(Line(T["Media_UpgradesTitle"], T["Feature_On"]));
            warnings.Add(Warning("Upgrades"));
        }
        // Duration stays empty until the build times are measured in the test VM (docs/vm-test-plan.md).
        return new ConfirmRequest(T["Media_Review_Title"], T.Format("Media_Review_Summary", source, c.OutputIso), changes, [], warnings, null, false)
        {
            Primary = T["Media_BuildButton"],
            Footer = T["Media_Review_Footer"],
        };
    }

    /// <summary>Where the files end up on the new PC, the first ten of them and how many more there are; null for none.</summary>
    internal static string? Targets(IEnumerable<IsoAddition> files, string separator)
    {
        const int shown = 10;
        var list = files.ToList();
        if (list.Count == 0) return null;
        var names = string.Join(separator, list.Take(shown).Select(f => f.Target));
        return list.Count > shown ? names + separator + T.Format("Drift_More", list.Count - shown) : names;
    }

    private static string ChangeTitle(string id) => Optimizer.Core.Tweaks.TweakCatalog.Current.Get(id) is { } t ? ChangeRunner.TitleOf(t, T.Language) : id;

    private static string AppName(string id) => CatalogData.Current.Apps.Apps.FirstOrDefault(a => a.Id == id)?.Name ?? id;

    private static ChangeLine Line(string what, string text) => new(what, "", text);

    /// <summary>An risky option's warning: its title, the risk its card header names and the rest its folded part says.</summary>
    private static string Warning(string option) =>
        T.Format("Media_Review_Warning", T[$"Media_{option}Title"], T[$"Media_{option}Text"] + " " + T[$"Media_{option}Detail"]);

    private static string EditionText(string editionTitle, string? build) =>
        build is { Length: > 0 } ? T.Format("Media_Summary_Edition", editionTitle, build) : editionTitle;

    private static string ProfileTitle(TuneroCopy copy) => T[$"Profile_{copy.Profile}"];

    /// <summary>The Windows language of the image: the download's, or the one the own ISO's image names.</summary>
    private static string? LanguageName(MediaChoices c) => CultureText(c.Source.Download?.LanguageCode ?? c.IsoLanguage);

    private static string? CultureText(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        try
        {
            return new CultureInfo(code).DisplayName;
        }
        catch (CultureNotFoundException)
        {
            return code;
        }
    }

    private static string SetupText(MediaChoices c) => SetupLine(c.AccountName, CultureText(c.Region));

    /// <summary>
    /// "Account Anna, format German (Austria)", for the setup card and the review. A part that is not chosen yet is left
    /// out, so no label stands without its value.
    /// </summary>
    internal static string SetupLine(string? accountName, string? regionText)
    {
        var name = accountName?.Trim() is { Length: > 0 } n ? n : null;
        var region = string.IsNullOrWhiteSpace(regionText) ? null : regionText;
        return (name, region) switch
        {
            ({ } a, { } r) => T.Format("Media_SetupSummary", a, r),
            ({ } a, null) => T.Format("Media_SetupSummaryNoRegion", a),
            (null, { } r) => T.Format("Media_SetupSummaryNoName", r),
            _ => T["Media_SetupSummaryNothing"],
        };
    }

    /// <summary>The ticked apps by group of the reviewed list, in the page's order; names the list does not know go last.</summary>
    private static IEnumerable<(string Group, int Count)> AppGroups(MediaChoices c)
    {
        var appx = CatalogData.Current.Appx;
        var groups = c.RemoveApps.GroupBy(name => appx.Apps.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))?.Group);
        foreach (var g in groups.OrderBy(g => g.Key is null ? int.MaxValue : GroupOrder(g.Key)))
            yield return (g.Key is null ? T["Media_Review_AppsOther"] : Labels.Current.Get(c.AppLanguage, $"debloatGroup.{g.Key}"), g.Count());
    }

    private static readonly string[] GroupKeys = ["consumer", "microsoft", "xbox", "media", "legacy", "thirdParty", "oem"];

    private static int GroupOrder(string key) => Array.IndexOf(GroupKeys, key) is var i and >= 0 ? i : GroupKeys.Length;
}
