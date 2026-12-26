using System.Text.RegularExpressions;
using Optimizer.Core.Findings;

namespace Optimizer.Core.Docs;

public sealed record LintIssue(string DocId, string Language, string Message)
{
    public override string ToString() => $"[{Language}] {DocId}: {Message}";
}

/// <summary>
/// Explanation lint. Severity: warning in Debug builds, error in Release builds: the caller decides.
/// </summary>
public static partial class DocLint
{
    public const int MaxSummaryLength = 200;

    public static IEnumerable<string> RequiredDocIds() =>
        FindingEngine.CreateChecks(null).SelectMany(c => c.DocIds).Distinct(StringComparer.Ordinal);

    /// <summary>Explanation pages for tweaks: every catalog entry plus the runtime fixes.</summary>
    public static IEnumerable<string> RequiredTweakDocIds() =>
        Tweaks.TweakCatalog.Current.Tweaks.Select(t => t.DocId)
            .Concat(Findings.Checks.RuntimeFixes.DocIds).Concat(Tweaks.DeviceTweaks.DocIds).Concat(Startup.StartupTweaks.DocIds).Concat(["service.change", "feature.change", "capability.change", "priority.change", Tools.PowerChoices.DocId, Power.PowerSettings.DocId, Apps.BrokenUninstall.DocId, Tweaks.ReapplyTask.TweakId, Tweaks.NewUserDefaults.Id])
            .Distinct(StringComparer.Ordinal);

    public static List<LintIssue> Run()
    {
        var issues = new List<LintIssue>();
        foreach (var id in RequiredTweakDocIds())
        foreach (var lang in DocStore.Languages)
        {
            var page = DocStore.Get(id, lang);
            if (page is null)
            {
                issues.Add(new LintIssue(id, lang, "missing explanation page"));
                continue;
            }
            issues.AddRange(Check(page, DocHeadings.TweakRequired[lang], [DocHeadings.GeneratedChanges[lang], DocHeadings.GeneratedUndo[lang]]));
        }

        // Every tweak needs at least one source and a valid impact (catalog lint).
        foreach (var t in Tweaks.TweakCatalog.Current.Tweaks)
        {
            if (t.Sources.Count == 0) issues.Add(new LintIssue(t.Id, "catalog", "no sources"));
            if (t.Impact.Gaming is < 0 or > 5) issues.Add(new LintIssue(t.Id, "catalog", "impact outside 0-5"));
            if (t.Impact.Effect.Count == 0) issues.Add(new LintIssue(t.Id, "catalog", "no effect tag"));
            if (t.Impact.Basis is not ("measured" or "situational" or "disputed")) issues.Add(new LintIssue(t.Id, "catalog", $"unknown basis '{t.Impact.Basis}'"));
            if (t.Actions.Count == 0 && !t.Hidden) issues.Add(new LintIssue(t.Id, "catalog", "no actions"));
            foreach (var o in t.ImpactOverrides.Where(o => o.Gaming is < 0 or > 5))
                issues.Add(new LintIssue(t.Id, "catalog", $"impact override {o.Gaming} outside 0-5"));
            issues.AddRange(CheckUndocumented(t));
            issues.AddRange(CheckSideEffects(t));
            foreach (var a in t.Actions.OfType<Actions.PowerSettingAction>())
                if (!Actions.PowerAliases.IsKnown(a.Subgroup) || !Actions.PowerAliases.IsKnown(a.Setting))
                    issues.Add(new LintIssue(t.Id, "catalog", "power setting must use a GUID or a known alias"));
        }
        foreach (var id in RequiredDocIds())
        foreach (var lang in DocStore.Languages)
        {
            var page = DocStore.Get(id, lang);
            if (page is null)
            {
                issues.Add(new LintIssue(id, lang, "missing explanation page"));
                continue;
            }
            issues.AddRange(Check(page, DocHeadings.FindingRequired[lang], [DocHeadings.Generated[lang]]));
            issues.AddRange(CheckResultPage(page));
        }

        // Every label key used must exist in both languages.
        var labels = Labels.Current;
        foreach (var lang in DocStore.Languages)
        foreach (var key in labels.Keys("en").Where(k => !labels.Has(lang, k)))
            issues.Add(new LintIssue("labels.json", lang, $"missing label '{key}'"));
        return issues;
    }

    public static IEnumerable<LintIssue> Check(DocPage page, string[] required, string[] generated)
    {
        var lang = page.Language;
        if (string.IsNullOrWhiteSpace(page.Title)) yield return new LintIssue(page.Id, lang, "missing '# Title'");
        // Before the first section only other titles, each in a block: text there is never shown.
        foreach (var line in page.OtherTitles.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("# ", StringComparison.Ordinal) && !l.StartsWith(":::", StringComparison.Ordinal)))
            yield return new LintIssue(page.Id, lang, $"text before the first section is not shown: '{line}'");

        var headings = page.Sections.Select(s => s.Heading).ToList();
        var position = -1;
        foreach (var h in required)
        {
            var i = headings.IndexOf(h);
            if (i < 0) yield return new LintIssue(page.Id, lang, $"missing section '## {h}'");
            else if (i < position) yield return new LintIssue(page.Id, lang, $"section '## {h}' out of order");
            else position = i;
        }
        foreach (var g in generated.Where(headings.Contains))
            yield return new LintIssue(page.Id, lang, $"'## {g}' is generated and must not be hand-written");
        if (!headings.Contains(DocHeadings.Sources[lang])) yield return new LintIssue(page.Id, lang, $"missing section '## {DocHeadings.Sources[lang]}'");

        foreach (var s in page.Sections.Where(s => string.IsNullOrWhiteSpace(StripDirectives(s.Body))))
            yield return new LintIssue(page.Id, lang, $"section '## {s.Heading}' is empty");

        // Summary ≤ 200 characters per variant (each variant is shown alone).
        var summary = page.Section(DocHeadings.Summary(lang))?.Body ?? "";
        foreach (var variantText in SplitVariants(summary))
        {
            var plain = PlaceholderPattern().Replace(variantText, "xxxxxxxx").Trim();
            if (plain.Length > MaxSummaryLength)
                yield return new LintIssue(page.Id, lang, $"summary is {plain.Length} characters (max {MaxSummaryLength})");
        }

        // Every [n] reference must resolve to an entry in the Sources section.
        var sources = page.Section(DocHeadings.Sources[lang])?.Body ?? "";
        var sourceNumbers = SourceEntryPattern().Matches(sources).Select(m => int.Parse(m.Groups[1].Value)).ToHashSet();
        var body = string.Join("\n", page.Sections.Where(s => s.Heading != DocHeadings.Sources[lang]).Select(s => s.Body));
        var cited = new HashSet<int>();
        foreach (Match m in ReferencePattern().Matches(body))
        {
            var n = int.Parse(m.Groups[1].Value);
            cited.Add(n);
            if (!sourceNumbers.Contains(n)) yield return new LintIssue(page.Id, lang, $"reference [{n}] has no entry under '## {DocHeadings.Sources[lang]}'");
        }
        // A source must support something on the page: a listed source the text never cites is removed or cited.
        foreach (var n in sourceNumbers.Where(n => !cited.Contains(n)).Order())
            yield return new LintIssue(page.Id, lang, $"source {n} is listed but the text never cites [{n}]");
    }

    /// <summary>
    /// Rules for the page of a check. A summary states a result, never what the check is for ("Checks that ..."), and a
    /// check that stopped, which has no values and no variant, has one too. Every goal gets a text where one does. The Fix
    /// button is only named where the row can have it.
    /// </summary>
    public static IEnumerable<LintIssue> CheckResultPage(DocPage page)
    {
        var lang = page.Language;
        var summary = page.Section(DocHeadings.Summary(lang))?.Body ?? "";
        var none = new Dictionary<string, string>();
        var unread = Text(summary, FindingStatus.Unknown, null, none, DocStore.DefaultGoal);
        if (unread.Length == 0 || unread.Contains("{{", StringComparison.Ordinal))
            yield return new LintIssue(page.Id, lang, "the summary has no text without values for a check that could not run (status Unknown, variant default)");

        // Without values the scan ran as administrator, as the released app always does.
        foreach (var section in page.Sections)
            if (AsAdministratorPattern().IsMatch(Text(section.Body, FindingStatus.Unknown, null, none, DocStore.DefaultGoal)))
                yield return new LintIssue(page.Id, lang, $"'## {section.Heading}' says to start Tunero as administrator outside '::: if notElevated': it runs as administrator already");
        // A check that could not run has only the values every page has.
        foreach (var name in PlaceholderPattern().Matches(Text(page.Section(DocHeadings.FindingRequired[lang][3])?.Body ?? "", FindingStatus.Unknown, null, none, DocStore.DefaultGoal))
                     .Select(m => m.Value.Trim('{', '}')).Distinct().Where(n => !CommonParams.Names.Contains(n)))
            yield return new LintIssue(page.Id, lang, $"the steps show '{{{{{name}}}}}' as it is when the check could not run: put it inside '::: if {name}'");
        if (page.Raw.Contains("No action needed", StringComparison.Ordinal))
            yield return new LintIssue(page.Id, lang, $"says 'No action needed': the app leaves out only '{DocHeadings.NothingToDo[lang]}' on a passed check");

        var purpose = lang == "de" ? PurposeDePattern() : PurposeEnPattern();
        var everything = string.Join("\n", page.Sections.Select(s => s.Body));
        var allSet = IfPattern().Matches(everything).Select(m => m.Groups[1].Value).Where(p => p != "fix").Distinct().ToDictionary(p => p, _ => "x");
        var button = lang == "de" ? "**Beheben**" : "**Fix**";
        foreach (var status in Enum.GetValues<FindingStatus>())
        foreach (var variant in Variants(everything))
        foreach (var goal in DocStore.Goals)
        foreach (var values in new[] { none, allSet })
        {
            var text = Text(summary, status, variant, values, goal);
            var where = $"status {status}, variant {variant ?? "default"}, goal {goal}";
            if (status is FindingStatus.Ok or FindingStatus.Unknown && purpose.IsMatch(text))
                yield return new LintIssue(page.Id, lang, $"the summary says what the check is for, not what it found ({where})");
            foreach (var section in page.Sections)
                if (goal != DocStore.DefaultGoal && Text(section.Body, status, variant, values, goal).Length == 0
                    && Text(section.Body, status, variant, values, DocStore.DefaultGoal).Length > 0)
                    yield return new LintIssue(page.Id, lang, $"'## {section.Heading}' has a text for gaming and none here ({where})");
            if (Text(everything, status, variant, values, goal).Contains(button, StringComparison.Ordinal))
                yield return new LintIssue(page.Id, lang, $"names the {button} button outside '::: if fix': the row can be without it ({where})");
        }
        foreach (var goal in GoalPattern().Matches(everything).SelectMany(m => m.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries)).Distinct().Where(g => !DocStore.Goals.Contains(g)))
            yield return new LintIssue(page.Id, lang, $"unknown goal '{goal}' (known: {string.Join(", ", DocStore.Goals)})");

        static string Text(string body, FindingStatus status, string? variant, IReadOnlyDictionary<string, string> values, string goal) =>
            DocStore.ApplyBlocks(body, new Finding { Id = "lint", Kind = FindingKind.Finding, Status = status, Variant = variant, Params = values }, goal).Trim();
    }

    [GeneratedRegex(@"\b(Start (Tunero|it|the app)|Starte (Tunero|es|die App|den Scan)( noch einmal| erneut)?|(Run the scan|Scan) again|Scanne( noch einmal)?) (as|als) (an )?[Aa]dministrator\b")]
    private static partial Regex AsAdministratorPattern();

    /// <summary>Every variant a text names, and none.</summary>
    internal static IReadOnlyList<string?> Variants(string body) =>
        VariantPattern().Matches(body)
            .SelectMany(m => m.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Where(v => v != "default").Distinct().Cast<string?>().Append(null).ToList();

    private static string StripDirectives(string body) =>
        string.Join("\n", body.Split('\n').Where(l => !l.TrimStart().StartsWith(":::", StringComparison.Ordinal)));

    /// <summary>
    /// Returns the text shown for every status × variant × goal combination (each is shown alone in the UI), once without
    /// and once with every ":::if" value set, so conditional text counts towards the length too.
    /// </summary>
    private static IEnumerable<string> SplitVariants(string body)
    {
        var variants = Variants(body);
        var allSet = IfPattern().Matches(body).Select(m => m.Groups[1].Value).Distinct().ToDictionary(p => p, _ => "x");
        foreach (var parameters in new[] { new Dictionary<string, string>(), allSet })
        foreach (var status in Enum.GetValues<FindingStatus>())
        foreach (var v in variants)
        foreach (var goal in DocStore.Goals)
        {
            var finding = new Finding { Id = "lint", Kind = FindingKind.Finding, Status = status, Variant = v, Params = parameters };
            yield return DocStore.ApplyBlocks(body, finding, goal);
        }
    }

    /// <summary>
    /// Tweak pages that may say "not documented" about something other than an undocumented value of their own: SysMain
    /// (about other memory features), the multiplane overlay value (NVIDIA documents it, Microsoft does not) and the page
    /// of retired tweaks.
    /// </summary>
    public static readonly string[] UndocumentedMentionAllowed = ["memory.sysmainOff", "gpu.mpoOff", "retired"];

    /// <summary>
    /// Undocumented tweaks that are marked permanent although their undocumented values are fully reversible: what cannot
    /// be undone comes from a documented value of the same tweak. privacy.inkingTypingOff: the documented policy "Turn off
    /// automatic learning" deletes the personal dictionary; its undocumented per-user values only set the Settings switch.
    /// storage.storageSenseOn: the undocumented value is the switch in Settings and goes back; what Storage Sense, a documented
    /// feature, deleted in between does not.
    /// </summary>
    public static readonly string[] UndocumentedPermanentAllowed = ["privacy.inkingTypingOff", "storage.storageSenseOn"];

    /// <summary>
    /// A tweak that uses an undocumented value says so on both pages, and a page that says so belongs to a tweak marked
    /// <see cref="Tweaks.TweakDefinition.Undocumented"/> (which the app shows as a badge). Undocumented values are only
    /// allowed for harmless, fully reversible changes below Expert risk; a tweak in
    /// <see cref="UndocumentedPermanentAllowed"/> may be permanent because of a documented value.
    /// </summary>
    public static IEnumerable<LintIssue> CheckUndocumented(Tweaks.TweakDefinition t)
    {
        var en = DocStore.Get(t.DocId, "en")?.Raw ?? "";
        var de = DocStore.Get(t.DocId, "de")?.Raw ?? "";
        if (t.Undocumented)
        {
            if (!UndocumentedEnPattern().IsMatch(en)) yield return new LintIssue(t.DocId, "en", "marked undocumented, but the page does not say that Microsoft does not document the value");
            if (!UndocumentedDePattern().IsMatch(de)) yield return new LintIssue(t.DocId, "de", "marked undocumented, but the page does not say that the value is not documented");
            if (t.EffectiveRisk == Tweaks.Risk.Expert
                || (t.Reversibility != Tweaks.Reversibility.Reversible && !UndocumentedPermanentAllowed.Contains(t.Id)))
                yield return new LintIssue(t.Id, "catalog", "undocumented values are allowed only for reversible changes below Expert risk");
            // Owner rule: an undocumented value is fine once it is proven to work; until then it is a preview.
            if (t.Proof.Count == 0 && !t.Preview)
                yield return new LintIssue(t.Id, "catalog", "undocumented and no \"proof\" that it works: mark it \"preview\" until a test shows the effect");
        }
        else if (!UndocumentedMentionAllowed.Contains(t.DocId) && UndocumentedEnPattern().IsMatch(en))
        {
            yield return new LintIssue(t.Id, "catalog", "the page says the value is undocumented, but the tweak is not marked \"undocumented\"");
        }
    }

    /// <summary>
    /// The words that name a symptom or a touched device in the English trade-offs. A tag without them would claim a side
    /// effect the page does not know, and the app would blame a change for it.
    /// </summary>
    private static readonly Dictionary<Tweaks.Symptom, string> SymptomWords = new()
    {
        [Tweaks.Symptom.Input] = @"mouse|keyboard|cursor|pointer|Num Lock|\bpen\b|shortcut|Windows \+ |\bShift\b",
        [Tweaks.Symptom.Display] = "black screens|stays black|tearing|washed out|look worse|shimmering|basic picture|never turns off",
        [Tweaks.Symptom.Sound] = "audio|WMA",
        [Tweaks.Symptom.Network] = @"\bnetworks?\b|latency can rise|VPN|Wi-Fi|\bapps may not work fully|DNS servers|transfers can run",
        [Tweaks.Symptom.GameStart] = "before a game starts|game will not start",
        [Tweaks.Symptom.Performance] = "stutter|behaves worse|frame rate|Lower performance|lower performance|take noticeably longer|slow to respond",
        [Tweaks.Symptom.Heat] = "temperature|heat|gets hot",
        [Tweaks.Symptom.Notifications] = "notif|messages|unread counts|waits for you|new updates|prompt",
        [Tweaks.Symptom.Printing] = "printer",
        [Tweaks.Symptom.Sleep] = "Hibernate option|waking|wakes|never sleeps",
        [Tweaks.Symptom.CameraMicrophone] = "camera|quick picture|Video calls|Dictation|dictation|wake word",
        [Tweaks.Symptom.Devices] = "Phone Link|phone|Bluetooth|wireless d|between devices|Copy on one PC|remotely",
        [Tweaks.Symptom.Search] = "[Ss]earch",
        [Tweaks.Symptom.Files] = "[Ff]iles|folders?",
        [Tweaks.Symptom.Websites] = @"\bsites?\b|checkout pages|web pages|download you wanted",
        [Tweaks.Symptom.SignIn] = "sign in yourself|smart card",
        [Tweaks.Symptom.Updates] = "[Uu]pdate|restarts|fixes also arrive",
        [Tweaks.Symptom.Apps] = @"\b[Aa]pps\b|features|\b[Pp]rograms?\b|A replacement you set up",
    };

    private static readonly Dictionary<Tweaks.Touched, string> TouchedWords = new()
    {
        [Tweaks.Touched.Capture] = "captur|[Rr]ecord",
        [Tweaks.Touched.Audio] = "audio",
        [Tweaks.Touched.Usb] = "USB|headset",
        [Tweaks.Touched.Overlay] = "overlay",
    };

    /// <summary>Every symptom and touched device a tweak names stands in the trade-offs of its page.</summary>
    public static IEnumerable<LintIssue> CheckSideEffects(Tweaks.TweakDefinition t)
    {
        var text = DocStore.Get(t.DocId, "en")?.Section(DocHeadings.TweakRequired["en"][4])?.Body ?? "";
        foreach (var s in t.CanAffect.Where(s => !Regex.IsMatch(text, SymptomWords[s])))
            yield return new LintIssue(t.Id, "catalog", $"canAffect names {s}, but the trade-offs on its page do not");
        foreach (var s in t.Touches.Where(s => !Regex.IsMatch(text, TouchedWords[s])))
            yield return new LintIssue(t.Id, "catalog", $"touches names {s}, but the trade-offs on its page do not");
    }

    [GeneratedRegex(@"does not document|not documented|undocumented", RegexOptions.IgnoreCase)]
    private static partial Regex UndocumentedEnPattern();

    [GeneratedRegex(@"nicht dokumentiert|undokumentiert|dokumentiert[^.]*\bnicht\b", RegexOptions.IgnoreCase)]
    private static partial Regex UndocumentedDePattern();

    [GeneratedRegex(@":::\s*if(?:not)?\s+(\w+)")]
    private static partial Regex IfPattern();

    [GeneratedRegex(@":::\s*goal\s+([\w,\s]+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex GoalPattern();

    [GeneratedRegex(@"^(Checks|Shows|Compares|Counts|Measures|Lists)\b")]
    private static partial Regex PurposeEnPattern();

    [GeneratedRegex(@"^(Prüft|Zeigt|Vergleicht|Zählt|Misst|Listet|Sucht)\b")]
    private static partial Regex PurposeDePattern();

    [GeneratedRegex(@"\{\{\w+\}\}")]
    private static partial Regex PlaceholderPattern();

    [GeneratedRegex(@"(?<!\]\()\[(\d+)\](?!\()")]
    private static partial Regex ReferencePattern();

    [GeneratedRegex(@"^\s*(\d+)\.\s", RegexOptions.Multiline)]
    private static partial Regex SourceEntryPattern();

    [GeneratedRegex(@":::\s*variant\s+([\w,\s]+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex VariantPattern();
}
