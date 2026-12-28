using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

public enum RowAction { None, Apply, ApplyAgain, Undo }

/// <summary>What can be done with a ticked row together with others. None: it is set already, so only a script or a setup takes it.</summary>
[Flags]
public enum PickKind
{
    None = 0,

    /// <summary>Applied in one batch.</summary>
    TurnOn = 1,

    /// <summary>This app changed it: undone in one batch.</summary>
    Undo = 2,

    /// <summary>Set back to how Windows ships it.</summary>
    Default = 4,

    /// <summary>It could be applied, but only with its own confirmation: risky, boot-critical, not fully reversible or a preview.</summary>
    Alone = 8,
}

/// <summary>One tweak: its row with a switch and its page in the details pane, in the current language.</summary>
public sealed class TweakItemViewModel : InspectorItem, IPickRow
{
    private readonly IPageHost? _owner;
    private bool _switch;

    /// <param name="subjectAsTitle">Lists of one kind (games, devices): the subject is the title, the section explains the rest.</param>
    /// <param name="profiled">The status seen through the active profile: its impact, recommendation and "works against".</param>
    public TweakItemViewModel(TweakStatus status, string lang, TweakEngine engine, IPageHost? owner, bool subjectAsTitle = false,
        ProfiledTweak? profiled = null, UsageProfile? profile = null)
    {
        _owner = owner;
        Status_ = status;
        var t = status.Tweak;
        var labels = Labels.Current;
        var page = DocStore.GetOrEnglish(t.DocId, lang);
        var title = page?.Title ?? t.Id;
        Title = t.Subject is { Length: > 0 } s ? subjectAsTitle ? SubjectTitle(t, s) : $"{title}: {ChangeRunner.SubjectText(s, lang)}" : title;
        Summary = subjectAsTitle && t.Subject is { Length: > 0 } ? "" : page?.Section(DocHeadings.Summary(page.Language))?.Body ?? "";

        // Turned back and left that way by the user: said, but nothing to look into.
        StatusText = labels.Get(lang, status.LeftAsIs ? "state.LeftAsIs" : $"state.{status.State}");
        Status = status.State switch
        {
            TweakState.Applied or TweakState.PendingRestart => "Ok",
            TweakState.RevertedByWindows when status.LeftAsIs => "Neutral",
            TweakState.Partial or TweakState.RevertedByWindows or TweakState.AppliedIneffective => "Problem",
            TweakState.Unsupported or TweakState.NotApplicable => "Unsupported",
            _ => "Neutral",
        };

        var impact = profiled?.Impact ?? status.Impact;
        Impact = Math.Max(impact, 0);
        var canChange = status.State is not (TweakState.NotApplicable or TweakState.Unsupported or TweakState.EnforcedByPolicy);
        var against = profiled is { WorksAgainst: true };
        (ImpactText, ImpactTooltip, EffectsText) = ImpactWords(status, profiled, profile, impact, labels, lang);
        // Lowers the profile's goal: say so with the reason as a warning under the title, on or off. In the faint detail
        // line, with the reason only in a tooltip, the row read as one more candidate for the profile. A row that is off
        // and cannot be turned on stays quiet: a warning about something nobody can do read as the loudest row.
        AgainstNote = against && (status.IsOn || canChange) ? ImpactTooltip : null;
        // The mark's pale bars say "disputed" only in the legend: its tooltip says it too.
        if (!against && t.Impact.Basis == "disputed" && ImpactTooltip.Length > 0)
            ImpactTooltip = Loc.Instance.Format("Impact_TooltipDisputed", ImpactTooltip.TrimEnd('.'));

        var badges = BadgesFor(t, labels, lang);
        if (status.IgnoredByEdge) badges.Insert(0, new(labels.Get(lang, "badge.edgeIgnores"), true, Loc.Instance["Confirm_EdgeIgnores"]));
        Badges = badges;
        BadgesText = string.Join(", ", badges.Select(b => b.Text));
        IsRecommended = profiled?.Recommended ?? status.Recommended;
        IsIgnored = profiled?.Ignored == true;
        var recReason = profiled is null ? t.RecommendReasonKey : profiled.ReasonKey;
        RecommendedText = IsRecommended
            ? labels.Get(lang, "badge.recommended") + (recReason is { } rk ? ": " + labels.Get(lang, rk) : "")
            : null;

        // Hard blocks disable the switch; the anti-cheat block can be overridden in the confirmation dialog.
        var hard = status.Blocks.Where(b => !b.CanOverride).ToList();
        // "Needs administrator rights" applies to every row; the page shows it once as a banner instead.
        var first = status.Blocks.FirstOrDefault(b => b.ReasonKey != "block.notElevated");
        BlockText = first is null ? null : ChangeRunner.BlockText(first, lang, plain: owner is { FullView: false });
        IsOn = status.IsOn;
        HasBackup = status.HasBackup;
        _switch = IsOn;
        // On: possible when not blocked. Off: possible when this app made the change (it has the original values).
        CanToggle = canChange && (IsOn ? HasBackup : hard.Count == 0);
        _needsAdmin = !CanToggle && hard.Any(b => b.ReasonKey == "block.notElevated");
        var outside = canChange && IsOn && !HasBackup ? Loc.Instance["Tweak_AlreadyOn"] : null;
        // Already on before this app: there is no original value to restore, so a switch could never be turned off.
        // Say that in words instead of showing a switch that looks broken.
        IsSetOutside = outside is not null;
        // A setting this app cannot change here (not readable, set by a policy, not for this PC) gets words instead of a
        // switch that is greyed out without a reason, as a setting made outside this app does.
        IsLocked = !canChange;
        // The details pane names the state in the row's words ("Already set", not "Applied"): the note under it says why. A
        // setting that is only partly on keeps "Partly applied" there: the rest can still be applied (the row offers Apply).
        // A setting that is partly on says so in the row too, with what Apply does: "Already set" with a note that the
        // app leaves it as it is read as a contradiction next to the Apply button.
        var partial = status.State == TweakState.Partial;
        if (IsSetOutside && !partial) StatusText = Loc.Instance["Tweak_AlreadyOnShort"];
        // Set outside Tunero, so there is no original to restore: the values Windows ships with, where a source states them.
        // Where the values are known to be the ones Windows ships with, there is nothing to set back; where they are neither
        // the tweak's nor Windows' own (another tool's), there is, though the tweak itself is not in effect. A policy of the
        // organization stays, also where it is what the tweak wants.
        OffersWindowsDefault = canChange && !HasBackup && !status.HeldByPolicy && WindowsDefaults.Offers(t) && (status.DiffersFromDefault ?? IsSetOutside);
        SwitchText = IsSetOutside ? (partial ? StatusText : Loc.Instance["Tweak_AlreadyOnShort"]) : IsLocked ? StatusText : null;
        SwitchTip = IsSetOutside && status.HeldByPolicy ? labels.Get(lang, TweakEngine.PolicyBlock)
            : IsSetOutside ? Loc.Instance[partial ? "Tweak_PartlyOnTip" : OffersWindowsDefault ? "Tweak_AlreadyOnTipDefault"
            : status.DiffersFromDefault == false ? "Tweak_AlreadyOnTipIsDefault" : "Tweak_AlreadyOnTip"] : LockedTip(status, lang);
        // On and off are what the switch shows, and the words in its place say the rest (their tooltip explains them): the
        // row's line names a state only when it is something else (partly applied, no longer in place).
        var stateShown = IsSetOutside || IsLocked || status.State is TweakState.NotApplied or TweakState.Applied;
        CompactMeta = stateShown ? "" : StatusText;
        // The badges are drawn as tags next to the title, and the impact as the rating mark beside the switch: neither is
        // repeated in this line, which keeps what the tweak affects. "Works against the profile" has no mark: the warning
        // under the title says it, with the reason. A tweak without any effect on the profile's goal (most privacy and Explorer settings) leaves "No FPS
        // effect" out too: the details still name it.
        var noEffect = Impact == 0 && !against;
        IsDisputed = t.Impact.Basis == "disputed";
        Rating = against ? null : Impact;
        MetaText = Meta(stateShown ? "" : StatusText, null, noEffect ? "" : EffectsText);
        if (OffersUndo) SwitchTip = $"{SwitchTip} {Loc.Instance["Tweak_LockedUndoTip"]}";
        TakenBack = profiled?.TakenBack;
        Note = TakenBack is { } undone ? string.Join(" ", new[] { Loc.Instance.Format("Tweak_TakenBack", VisitText.Day(undone.LocalDateTime, DateTime.Now)), SwitchTip }.OfType<string>()) : SwitchTip;
        // Only real blocks are shown as a warning; "set outside this app" is part of the detail line.
        ToggleNote = canChange && !IsOn && hard.Count > 0 ? BlockText : null;
        Action = ActionFor(status.State, canChange, HasBackup);
        ActionText = Action switch
        {
            RowAction.Undo => Loc.Instance["Tweak_Undo"],
            RowAction.Apply => Loc.Instance["Tweak_TurnOn"],
            RowAction.ApplyAgain => Loc.Instance["Tweak_Reapply"],
            _ => null,
        };
        ActionEnabled = Action == RowAction.Undo || hard.Count == 0;
        Pick = PickFor(status, canChange && hard.All(b => b.ReasonKey == "block.notElevated"), OffersWindowsDefault);
        var risk = t.EffectiveRisk;
        RiskText = labels.Get(lang, $"risk.{risk}");
        RiskTip = risk switch { Risk.Expert => Loc.Instance["Badge_TipExpert"], Risk.Moderate => Loc.Instance["Badge_TipModerate"], _ => Loc.Instance["Badge_TipSafe"] };
        NeedsText = t.Restart ? Loc.Instance["Tweaks_NeedsRestart"] : t.SignOut ? Loc.Instance["Tweaks_NeedsSignOut"] : "";
        ValueText = t.Value is { } value && status.CurrentValue is { } number ? value.Text(lang, number) : null;
        RowBadges = RowBadgesOf(t, badges, labels, lang);
        TitleTip = string.Join("\n\n", new[] { Summary, RecommendedText, AgainstNote, ToggleNote }.Where(x => !string.IsNullOrEmpty(x)));
        // In the details pane there is no page banner: missing admin rights are named here too.
        var adminNote = status.Blocks.Any(b => b.ReasonKey == "block.notElevated") ? ChangeRunner.BlockText(status.Blocks.First(b => b.ReasonKey == "block.notElevated"), lang) : null;
        ActionNote = Action is RowAction.Undo or RowAction.None ? null : BlockText ?? adminNote;

        // A number the organization set stays; everywhere else one can be chosen, also over one that another program set.
        if (t.Value is { } own && owner is not null && canChange && !status.HeldByPolicy) Editor = new OwnNumber(this, own, owner, lang);

        // Built when the row is opened: the document reads the current values from the system.
        var heading = Title;
        // Where everyday words stand over it (PaneName), the summary would say the same once more.
        MarkdownFactory = () => Document(page, heading, t, engine, labels, lang, ValuesFirst, withoutSummary: owner is { FullView: false } && PlainTexts.Of(t.Id, lang) is not null);
    }

    /// <summary>
    /// The words of the rating mark, its tooltip and what the tweak affects, for the active profile. A tweak that works
    /// against the profile says that with the reason in place of a rating, and names no effects.
    /// </summary>
    private static (string Text, string Tooltip, string Effects) ImpactWords(TweakStatus status, ProfiledTweak? profiled,
        UsageProfile? profile, int impact, Labels labels, string lang)
    {
        if (profiled is { WorksAgainst: true })
        {
            var why = profiled.ReasonKey is { } k ? labels.Get(lang, k) : "";
            var text = Loc.Instance["Impact_Against"];
            return (text, string.IsNullOrEmpty(why) ? text : $"{text}: {why}", "");
        }
        var goal = profile?.Goal ?? "gaming";
        var catalogView = profile is null || profile.UsesCatalog;
        var reason = catalogView && status.ImpactReasonKey is { } r ? ". " + labels.Get(lang, r) : "";
        // A usage profile rates every tweak for its one goal: "Affects: everyday use" on every row said nothing per row.
        // The goal stays in the mark's tooltip and in the details.
        var effects = catalogView ? string.Join(", ", status.Effects.Select(e => labels.Get(lang, $"effect.{e}"))) : "";
        return (ImpactNames.InWords(impact, status.Tweak.Impact.Basis == "disputed"),
            Loc.Instance.Format("Impact_TooltipGoal", labels.Get(lang, $"effect.{goal}"), impact) + reason, effects);
    }

    /// <summary>
    /// The tags under the title: risks (caution color) first, then facts about the change. Each tag explains itself in
    /// its tooltip. The confirmation shows the same ones (<see cref="ChangeRunner.ConfirmRequestFor"/>).
    /// </summary>
    internal static List<Badge> BadgesFor(TweakDefinition t, Labels labels, string lang)
    {
        var badges = new List<Badge>();
        if (t.EffectiveRisk != Risk.Safe)
            badges.Add(new(labels.Get(lang, $"badge.risk{t.EffectiveRisk}"), true,
                t.EffectiveRisk == Risk.Expert ? Loc.Instance["Badge_TipExpert"] : Loc.Instance["Badge_TipModerate"]));
        if (t.IsBootCritical) badges.Add(new(labels.Get(lang, "badge.bootCritical"), true, Loc.Instance["Badge_TipBoot"]));
        if (t.AntiCheatSensitive) badges.Add(new(labels.Get(lang, "badge.antiCheat"), true, Loc.Instance["Badge_TipAntiCheat"]));
        if (t.Reversibility != Reversibility.Reversible)
            badges.Add(new(labels.Get(lang, $"reversibility.{t.Reversibility}"), true,
                t.Reversibility == Reversibility.Reinstall ? Loc.Instance["Badge_TipReinstall"] : Loc.Instance["Badge_TipPermanent"]));
        if (t.Preview) badges.Add(new(labels.Get(lang, "badge.preview"), false, labels.Get(lang, t.PreviewKey)));
        if (t.Undocumented) badges.Add(new(labels.Get(lang, "badge.undocumented"), false, Loc.Instance["Badge_TipUndocumented"]));
        if (t.Impact.Basis == "disputed") badges.Add(new(labels.Get(lang, "badge.disputed"), false, Loc.Instance["Badge_TipDisputed"]));
        if (t.Restart) badges.Add(new(labels.Get(lang, "badge.restart"), false, Loc.Instance["Badge_TipRestart"]));
        if (t.SignOut) badges.Add(new(labels.Get(lang, "badge.signOut"), false, Loc.Instance["Badge_TipSignOut"]));
        if (t.TakesMinutes) badges.Add(new(labels.Get(lang, "badge.takesMinutes"), false, Loc.Instance["Badge_TipMinutes"]));
        return badges;
    }

    /// <summary>
    /// What can be done with this row together with others. The batch takes only what Apply recommended takes; the rest keeps
    /// its own confirmation (its switch). A change this app made can always be undone with the others. Missing admin rights
    /// block every row alike: the page says so once.
    /// </summary>
    /// <param name="canApply">This app can write it here, and no hard block is in the way besides missing administrator rights.</param>
    private static PickKind PickFor(TweakStatus status, bool canApply, bool offersDefault)
    {
        // What the user left turned back is applied again only with its own switch.
        var open = canApply && !status.LeftAsIs && (!status.IsOn || status.State == TweakState.Partial);
        return (status.HasBackup ? PickKind.Undo : PickKind.None)
            | (!open ? PickKind.None : status.Tweak.IsBatchSafe ? PickKind.TurnOn : PickKind.Alone)
            | (offersDefault && status.Tweak.IsBatchSafe ? PickKind.Default : PickKind.None);
    }

    /// <summary>The tags of the row in the table: what no column says (the risk, a restart and disputed evidence have one).</summary>
    private static List<Badge> RowBadgesOf(TweakDefinition t, List<Badge> badges, Labels labels, string lang)
    {
        string[] inColumns = [labels.Get(lang, $"badge.risk{t.EffectiveRisk}"), labels.Get(lang, "badge.disputed"), labels.Get(lang, "badge.restart"), labels.Get(lang, "badge.signOut")];
        return badges.Where(b => !inColumns.Contains(b.Text)).ToList();
    }

    /// <summary>
    /// The inspector document: the hand-written sections plus the generated "What changes" and "Undo". It reads the
    /// current values from the system (the preview), so the row builds it only when it is opened.
    /// </summary>
    /// <param name="valuesFirst">The full view: the exact values come first.</param>
    private static string Document(DocPage? page, string heading, TweakDefinition t, TweakEngine engine, Labels labels, string lang, bool valuesFirst, bool withoutSummary)
    {
        if (page is null) return $"# {heading}";
        // A break opportunity after each backslash, so a long registry path wraps at a key, not inside a name.
        var changes = ChangeRunner.ShortTargets(engine.Preview(t)).Select(c => c with { Target = c.Target.Replace("\\", "\\" + ClipboardText.Break) }).ToList();
        var notes = new List<string>();
        if (t.Scope == TweakScope.User || t.Actions.OfType<Optimizer.Core.Actions.RegistryAction>().Any(a => a.Hive == Optimizer.Core.Actions.Hive.User))
            notes.Add(labels.Get(lang, "changes.userScope"));
        // An undocumented value can stop working with any Windows update: where and when it was last seen working.
        if (t.ProvenOn is { } proven) notes.Add(Loc.Instance.Format("Tweak_ProvenOn", proven, DateText.Date(proven.Date.ToDateTime(TimeOnly.MinValue))));
        if (t.BrokenFrom is { } broken) notes.Add(Loc.Instance.Format("Tweak_BrokenFrom", broken));
        if (valuesFirst && TweakCatalog.Current.Get(t.Id) is not null) notes.Add(Loc.Instance.Format("Tweak_CommandId", $"`{t.Id}`"));
        var undo = new List<string> { labels.Get(lang, t.Reversibility switch { Reversibility.Reinstall => "undo.reinstall", Reversibility.Permanent => "undo.permanent", _ => "undo.reversible" }) };
        if (t.Restart) undo.Add(labels.Get(lang, "undo.restart"));
        if (t.SignOut) undo.Add(labels.Get(lang, "undo.signOut"));
        if (t.IsBootCritical) undo.Add(labels.Get(lang, "undo.bootCritical"));
        if (t.Preview) undo.Add(labels.Get(lang, t.PreviewKey));
        return $"# {heading}\n\n" + DocStore.RenderTweak(page, changes, notes, string.Join(" ", undo), valuesFirst: valuesFirst, withoutSummary: withoutSummary);
    }

    /// <summary>Why this app does not change a setting in this state (shown in place of the switch and in the details).</summary>
    private static string? LockedTip(TweakStatus status, string lang) => status.State switch
    {
        TweakState.Unsupported => Loc.Instance["Tweak_CannotReadTip"],
        TweakState.EnforcedByPolicy => Labels.Current.Get(lang, TweakEngine.PolicyBlock),
        TweakState.NotApplicable when status.WhyNot is { } why and not NotApplicableReason.Other =>
            Labels.Current.Get(lang, $"notApplicable.{why}{(status.Hardware is { } part ? $".{part}" : "")}") + (status.SettingsUri is null ? "" : " " + Labels.Current.Get(lang, "notApplicable.settings")),
        TweakState.NotApplicable => Loc.Instance["Tweak_NotApplicableTip"],
        _ => null,
    };

    /// <summary>
    /// What the row's button does. A change no longer in place, and one of this app that is only partly in place (a newer version
    /// sets one more value, an adapter was added since), come first: such a tweak has a backup, but the button applies it
    /// again (as its label says) and adds what is missing. Undo stays available on the row's switch and the Changes page.
    /// A setting this app cannot change here (<paramref name="canChange"/> false) keeps the undo of a change made earlier.
    /// </summary>
    public static RowAction ActionFor(TweakState state, bool canChange, bool hasBackup) =>
        !canChange ? hasBackup ? RowAction.Undo : RowAction.None
        : state == TweakState.RevertedByWindows || state == TweakState.Partial && hasBackup ? RowAction.ApplyAgain
        : hasBackup ? RowAction.Undo
        : state is TweakState.Applied or TweakState.PendingRestart or TweakState.AppliedIneffective ? RowAction.None
        : RowAction.Apply;

    public RowAction Action { get; }

    /// <summary>What the bar under the list can do with this row when it is ticked.</summary>
    public PickKind Pick { get; }

    /// <summary>Every row this app can write or undo here: a script or a setup also takes what is set already.</summary>
    public bool CanPick => !IsLocked || HasBackup;

    /// <summary>Why the row cannot be ticked: this app cannot change it here.</summary>
    public string? PickNote => CanPick ? null : SwitchTip ?? Loc.Instance["Tweaks_PickLocked"];

    /// <summary>The row's box; the page keeps the ticks by tweak id, so a rebuild after a scan keeps them.</summary>
    public bool IsPicked
    {
        get => _picked;
        set
        {
            if (value && !CanPick) value = false;
            if (SetProperty(ref _picked, value)) PickChanged?.Invoke(this);
        }
    }

    /// <summary>Set by the Tweaks page for its own rows.</summary>
    internal Action<TweakItemViewModel>? PickChanged { get; set; }

    public string PickLabel => Loc.Instance.Format("Programs_SelectName", Title);

    private bool _picked;

    // ---- the row in the table ----

    public string RowName => Title;

    /// <summary>The state first: the row's switch is inside it, and a screen reader reads the row on its own.</summary>
    public string? RowHelp => Sentences(CompactMeta.Length == 0 ? StatusText : null, SpokenText);

    /// <summary>Its title is cut off where the column is narrow: the whole of it, what it does, and what speaks for or against it.</summary>
    public string TitleTip { get; }

    public string RiskText { get; }
    public string RiskTip { get; }
    public bool IsRisky => Tweak.EffectiveRisk == Risk.Expert;

    /// <summary>"Restart" or "Sign-out"; empty when it works at once.</summary>
    public string NeedsText { get; }

    /// <summary>The number that is set now, for a tweak whose value can be chosen.</summary>
    public string? ValueText { get; }

    public IReadOnlyList<Badge> RowBadges { get; }

    /// <summary>It works against the profile's goal: a word in the place of the rating, with the reason as its tooltip.</summary>
    public bool IsAgainst => AgainstNote is not null;

    /// <summary>The field for a number of one's own; null for a tweak that takes none.</summary>
    public override object? Editor { get; }

    /// <summary>Beside the field for a number, whose Apply sets the number in it, a second Apply would set another one.</summary>
    public override bool ShowsAction => HasAction && (Editor is null || Action is not (RowAction.Apply or RowAction.ApplyAgain));

    public TweakStatus Status_ { get; }
    public TweakDefinition Tweak => Status_.Tweak;
    public string BadgesText { get; }
    public bool IsRecommended { get; }
    public string? RecommendedText { get; }

    /// <summary>Its recommendation is ignored: the details pane offers Stop ignoring.</summary>
    public bool IsIgnored { get; }

    /// <summary>Recommended, in the Overview's plan or flagged against the profile: the details pane offers to ignore that.</summary>
    public bool OffersIgnore { get; init; }

    public string IgnoreText => Loc.Instance["Tweaks_Ignore"];

    /// <summary>When the user undid it, which is why it is not recommended any more; null for every other tweak.</summary>
    public DateTimeOffset? TakenBack { get; }

    public string StopIgnoringText => Loc.Instance[TakenBack is null ? "Findings_StopIgnoring" : "Tweak_RecommendAgain"];
    public string? BlockText { get; }
    public bool IsOn { get; }
    public bool HasBackup { get; }
    public bool CanToggle { get; }

    /// <summary>On, but not changed by this app (Windows default, policy or another tool): shown as text, not as a switch.</summary>
    public bool IsSetOutside { get; }

    /// <summary>Not as Windows ships it, not changed by this app, and every value has a sourced Windows default: the details pane offers to set it back.</summary>
    public bool OffersWindowsDefault { get; }

    /// <summary>This app cannot change it here (not readable, set by a policy, not for this PC): shown as text, not as a switch.</summary>
    public bool IsLocked { get; }

    /// <summary>This app changed it before it was locked: the row has a button for the undo, since it has no switch.</summary>
    public bool OffersUndo => IsLocked && HasBackup;

    public string UndoLabel => Loc.Instance.Format("Changes_UndoName", Title);

    public bool ShowSwitch => !IsSetOutside && !IsLocked;

    /// <summary>Windows keeps the tweak from working here, and its own Settings page has the switch: the row and the details open it.</summary>
    public bool OffersSettings => Status_.SettingsUri is not null;

    public string SettingsLabel => Loc.Instance.Format("Tweak_OpenSettingsName", Title);

    /// <summary>The tweak writes to a registry key the Registry Editor can show.</summary>
    public bool HasRegistryKey => RegistryEditor.KeyOf(Tweak) is not null;

    /// <summary>A script can do all of it: nothing that goes through a driver, the boot settings or the power plans of this PC.</summary>
    public bool OffersScript => ScriptSet.Offers(Tweak);

    /// <summary>What it writes has a path: a key of the registry or a task. "Copy paths" copied the name of a power setting otherwise.</summary>
    public bool HasPaths => HasRegistryKey || Tweak.Actions.Any(a => a is Optimizer.Core.Actions.RegistryKeyAction or Optimizer.Core.Actions.ScheduledTaskAction);

    /// <summary>The note in everyday words, for the simple view; null where there is none of its own.</summary>
    public string? PlainNote => TakenBack is null && IsSetOutside && SwitchTip == Loc.Instance["Tweak_AlreadyOnTip"] ? Loc.Instance["Tweak_AlreadyOnTipPlain"] : null;

    /// <summary>It changes something that can be looked at or taken along; false for every other kind of row, by the binding's fallback.</summary>
    public bool HasTargets => Tweak.Actions.Count > 0;

    /// <summary>The words in place of the switch ("Already set", "Not supported"); null while the switch shows.</summary>
    public string? SwitchText { get; }

    /// <summary>Why <see cref="SwitchText"/> stands there; the details pane shows it as its note.</summary>
    public string? SwitchTip { get; }

    /// <summary>Rows in lists of one kind (games, devices): only a state worth reading; the section names impact and tags.</summary>
    public string CompactMeta { get; }
    public string? ToggleNote { get; }

    /// <summary>Shown when the tweak works against the active profile (for example costs battery life), with the reason.</summary>
    public string? AgainstNote { get; }

    public override string SpokenText => Sentences(AgainstNote, ToggleNote, MetaText, RecommendedText, Summary, IsLocked || Rating is not > 0 ? null : ImpactText, BadgesText);

    /// <summary>What a screen reader adds to the switch: only what speaks against turning it on, or has to be known first.</summary>
    public string SwitchHelp => Sentences(_needsAdmin ? Loc.Instance["Banner_AdminToApply"] : null, AgainstNote, ToggleNote, BadgesText);

    // Shown once, as the bar over the list; who hears a switch that is off hears the reason with it.
    private readonly bool _needsAdmin;

    public override string Key => KeyOf(Tweak);
    public override string? PageId => Tweak.DocId;

    private bool ValuesFirst => _owner?.FullView == true;

    protected override string DocumentKey => ValuesFirst ? Key + "|values" : Key;

    /// <summary>The <see cref="Key"/> of the row for <paramref name="tweak"/>.</summary>
    internal static string KeyOf(TweakDefinition tweak) => "tweak:" + tweak.Id;

    /// <summary>
    /// Bound two-way to the row's switch. Setting it starts apply (on) or undo (off); the switch then shows the real
    /// state again (cancelled = it flips back, done = the rescan rebuilds the row).
    /// </summary>
    public bool SwitchState
    {
        get => _switch;
        set
        {
            if (value == _switch) return;
            _switch = value;
            OnPropertyChanged();
            if (_owner is not null && value != IsOn) _owner.ToggleAsync(this, value).Forget("tweak switch");
            else ResetSwitch();
        }
    }

    /// <summary>Shows the real state again; after a change that was made, its new state until the rescan rebuilds the row.</summary>
    public void ResetSwitch(bool? changedTo = null)
    {
        _switch = changedTo ?? IsOn;
        OnPropertyChanged(nameof(SwitchState));
    }

    /// <summary>
    /// A row titled by its subject alone: the device rows say which change they are, as MSI mode and interrupt affinity of
    /// one card sat side by side with nothing but the device name (and "> CPU 2") to tell them apart.
    /// </summary>
    private static string SubjectTitle(TweakDefinition t, string subject)
    {
        if (t.DocId == DeviceTweaks.MsiDoc) return Loc.Instance.Format("Device_MsiRow", subject);
        if (t.DocId != DeviceTweaks.AffinityDoc) return subject;
        var at = subject.LastIndexOf(DeviceTweaks.CpuSeparator, StringComparison.Ordinal);
        return at < 0 ? Loc.Instance.Format("Device_AffinityRowPlain", subject)
            : Loc.Instance.Format("Device_AffinityRow", subject[..at], subject[(at + DeviceTweaks.CpuSeparator.Length)..]);
    }
}

/// <summary>
/// A tag on a tweak row (Preview, Restart, Moderate risk); <paramref name="Caution"/> draws it in the caution color,
/// <paramref name="Tip"/> says what it means.
/// </summary>
public sealed record Badge(string Text, bool Caution, string? Tip = null)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Text;
}
