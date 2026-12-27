using Optimizer.Core.Findings;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Profiles;

/// <summary>Catalog/Data/profiles.json.</summary>
public sealed class ProfileCatalog
{
    public List<UsageProfile> Profiles { get; init; } = [];

    public UsageProfile Default => Profiles.First(p => p.Id == UsageProfile.GamingId);

    public UsageProfile Get(string? id) => Profiles.FirstOrDefault(p => p.Id == id) ?? Default;

    /// <summary>The profile that fits this PC best (highest priority whose condition matches), else Gaming.</summary>
    public UsageProfile Suggest(Facts facts) =>
        Profiles.Where(p => p.SuggestWhen is not null && p.SuggestWhen.Evaluate(facts) && p.IsAvailable(facts))
            .OrderByDescending(p => p.SuggestPriority)
            .FirstOrDefault() ?? Default;

    /// <summary>The profile with this id when this PC offers it (laptop profiles only on laptops); null otherwise.</summary>
    public UsageProfile? Offered(string? id, Facts facts) => Profiles.FirstOrDefault(p => p.Id == id && p.IsAvailable(facts));

    /// <summary>
    /// The profile the first sign-in of Tunero's install media applies for <paramref name="requested"/>: the media is often
    /// built on another PC, so on a laptop a profile for every PC becomes the laptop profile of its goal (Gaming: Laptop
    /// gaming). The goal is already chosen, so the laptop profile's suggestWhen is not asked: right after the install the
    /// graphics card often still runs on Microsoft's basic driver and would not count as discrete. Laptop profiles,
    /// unknown ids and goals without a laptop profile stay as requested.
    /// </summary>
    public string ForNewPc(string requested, Facts facts) =>
        Profiles.FirstOrDefault(p => p.Id == requested) is { LaptopOnly: false } profile
        && Profiles.Where(p => p.LaptopOnly && p.Goal == profile.Goal && p.IsAvailable(facts))
            .OrderByDescending(p => p.SuggestPriority).FirstOrDefault() is { } laptop
            ? laptop.Id
            : requested;

    /// <summary>
    /// The profile in use without a request, the same for the window and the command line: the saved one when this PC
    /// offers it; nothing saved yet, the one that fits this PC best (the window then saves it); saved but not offered
    /// here (a laptop profile copied to a desktop, an id a later version dropped), Gaming, without changing what is saved.
    /// </summary>
    public ProfileChoice Choose(string? saved, Facts facts) =>
        saved is null ? new(Suggest(facts), ProfileSource.Suggested)
        : Offered(saved, facts) is { } profile ? new(profile, ProfileSource.Saved)
        : new(Default, ProfileSource.Fallback);

    /// <summary>
    /// The profile for a run that names one (--profile): that one, or null when this version does not know it or this
    /// PC does not offer it. Without a request (<paramref name="requested"/> null), <see cref="Choose(string?, Facts)"/>.
    /// </summary>
    public ProfileChoice? Choose(string? requested, string? saved, Facts facts) =>
        requested is null ? Choose(saved, facts)
        : Offered(requested, facts) is { } profile ? new(profile, ProfileSource.Requested)
        : null;
}

/// <summary>Where the profile in use came from (<see cref="ProfileCatalog.Choose(string?, string?, Facts)"/>).</summary>
public enum ProfileSource
{
    /// <summary>Named with --profile.</summary>
    Requested,
    /// <summary>The one saved in the app.</summary>
    Saved,
    /// <summary>Nothing saved yet: the one that fits this PC best.</summary>
    Suggested,
    /// <summary>The saved one is not offered on this PC: Gaming.</summary>
    Fallback,
}

public sealed record ProfileChoice(UsageProfile Profile, ProfileSource Source);

/// <summary>
/// What the PC is mainly used for. A profile does not change any setting by itself: it decides what "Apply
/// recommended" includes, how much each tweak and finding matters (impact on the profile's goal), which applied changes
/// work against the goal, and which findings count for the readiness score.
/// </summary>
public sealed class UsageProfile
{
    public const string GamingId = "gaming";

    public required string Id { get; init; }

    /// <summary>WPF-UI SymbolRegular name for the picker.</summary>
    public string Icon { get; init; } = "Games24";

    /// <summary>gaming | battery | everyday | quiet: what impact numbers mean (labels "goal.*", "effect.*").</summary>
    public string Goal { get; init; } = "gaming";

    /// <summary>Battery profiles make no sense without a battery: offered only on laptops.</summary>
    public bool LaptopOnly { get; init; }

    public Condition? SuggestWhen { get; init; }
    public int SuggestPriority { get; init; }

    /// <summary>
    /// Gaming profiles use the catalog's gaming impact and recommendation rules for every tweak (except the excluded
    /// categories), with the entries in <see cref="Tweaks"/> as overrides. Other profiles only rate the listed tweaks
    /// and findings.
    /// </summary>
    public bool UsesCatalog { get; init; }

    /// <summary>Categories made for other profiles (battery, noise, productivity) that a catalog profile leaves out.</summary>
    public List<string> ExcludeCategories { get; init; } = [];

    public List<ProfileTweak> Tweaks { get; init; } = [];

    /// <summary>Finding id -> impact on this profile's goal (0-5). -1 hides the finding in this profile.</summary>
    public Dictionary<string, int> Findings { get; init; } = [];

    public bool IsAvailable(Facts facts) => !LaptopOnly || facts.Get("system.laptop") is true;

    public ProfileTweak? Entry(string tweakId) => Tweaks.FirstOrDefault(t => t.Id == tweakId);
}

/// <summary>How one tweak relates to a profile. Negative impact = works against the profile's goal.</summary>
public sealed class ProfileTweak
{
    public required string Id { get; init; }

    /// <summary>-5..5; null in a catalog profile = the catalog's gaming impact.</summary>
    public int? Impact { get; init; }

    /// <summary>Recommended when this matches ({} = always); null in a catalog profile = the catalog rule.</summary>
    public Condition? RecommendWhen { get; init; }

    /// <summary>The entry only counts on PCs where this matches (a reason about laptops says nothing to a desktop); null: on every PC.</summary>
    public Condition? When { get; init; }

    /// <summary>Every condition of the entry.</summary>
    public IEnumerable<Condition> Conditions() => new[] { When, RecommendWhen }.OfType<Condition>();

    /// <summary>Label key: why it is recommended, or why it works against the profile.</summary>
    public string? ReasonKey { get; init; }

    /// <summary>
    /// The tweak's "on" state can simply be the Windows or plan default (processor boost on, for example): only flag it
    /// as working against the profile when this app made the change.
    /// </summary>
    public bool OnlyIfChanged { get; init; }
}

/// <summary>A tweak's status seen through a profile.</summary>
/// <param name="Flagged">On, works against the profile, and is a real change on this PC (shown as a warning).</param>
/// <param name="Ignored">
/// The user ignores what the app says about it (a recommendation that does not fit how this PC is used): it is neither
/// recommended nor flagged, in any profile, and can still be turned on or off by hand. So is a recommended change somebody
/// turned back that the user leaves as it is (<see cref="TweakStatus.LeftAsIs"/>).
/// </param>
public sealed record ProfiledTweak(TweakStatus Status, int Impact, bool Relevant, bool Recommended, string? ReasonKey, bool Flagged = false, bool Ignored = false)
{
    /// <summary>
    /// When the user undid this change: it would be recommended, or offered as the fix of a problem, but they have decided
    /// (<see cref="Optimizer.Core.History.TakenBack"/>). It is <see cref="Ignored"/> then; null for every other one.
    /// </summary>
    public DateTimeOffset? TakenBack { get; init; }

    public TweakDefinition Tweak => Status.Tweak;

    /// <summary>Lowers the profile's goal (for example costs battery life in the Battery profile).</summary>
    public bool WorksAgainst => Impact < 0;

    /// <summary>
    /// Can be offered as the fix of a finding: fixes it, is not on yet or only in part (what is missing is the problem),
    /// applies to this PC, does not work against the profile and nothing but missing administrator rights blocks it (a
    /// conflict would make the offer fail).
    /// </summary>
    public bool CanFix(string findingId) =>
        Tweak.Fixes.Contains(findingId) && (!Status.IsOn || Status.State == TweakState.Partial) && !WorksAgainst
        && Status.State is not (TweakState.NotApplicable or TweakState.Unsupported)
        && Status.Blocks.All(b => b.CanOverride || b.ReasonKey == "block.notElevated");
}

public static class ProfileView
{
    /// <param name="ignored">Ids of the tweaks the user ignores (<see cref="ProfiledTweak.Ignored"/>).</param>
    public static ProfiledTweak For(UsageProfile profile, TweakStatus s, Facts facts, IReadOnlySet<string>? ignored = null)
    {
        var entry = profile.Entry(s.Tweak.Id) is { } own && own.When?.Evaluate(facts) != false ? own : null;
        var catalog = profile.UsesCatalog && !profile.ExcludeCategories.Contains(s.Tweak.Category);
        var isIgnored = ignored?.Contains(s.Tweak.Id) == true;
        if (entry is null && !catalog) return new ProfiledTweak(s, 0, false, false, null, Ignored: isIgnored);

        var impact = entry?.Impact ?? (catalog ? s.Impact : 0);
        bool recommended;
        if (entry?.RecommendWhen is { } when) recommended = impact > 0 && when.Evaluate(facts) && CanRecommend(s);
        else recommended = entry?.Impact is null && catalog && s.Recommended;
        var reason = entry?.ReasonKey ?? (recommended && catalog ? s.Tweak.RecommendReasonKey : null);
        var flagged = impact < 0 && s.IsOn && (entry?.OnlyIfChanged != true || s.HasBackup);
        // Edge would ignore it in this user's profile: nothing to recommend, though it can still be turned on.
        if (s.IgnoredByEdge) recommended = false;
        isIgnored |= s.LeftAsIs && recommended;
        return new ProfiledTweak(s, impact, true, recommended && !isIgnored, reason, flagged && !isIgnored, isIgnored);
    }

    public static IReadOnlyList<ProfiledTweak> For(UsageProfile profile, IEnumerable<TweakStatus> statuses, Facts facts, IReadOnlySet<string>? ignored = null) =>
        statuses.Select(s => For(profile, s, facts, ignored)).ToList();

    /// <summary>
    /// A fix built for this PC (runtime) is not offered while a tweak it conflicts with (declared or by a shared target) is
    /// on, or holds a change of this app that the engine would protect by blocking the fix. A leftover another tool wrote can
    /// read as such a tweak (IPv6 off altogether contains "prefer IPv4"): there only this app's own changes count.
    /// </summary>
    public static bool RuntimeFixAllowed(TweakDefinition fix, IEnumerable<ProfiledTweak> tweaks) =>
        !tweaks.Any(p => (p.Status.HasBackup || p.Status.IsOn && !Core.Findings.Checks.LeftoverFixes.IsId(fix.Id)) && TargetOverlap.Conflict(fix, p.Tweak));

    /// <summary>Same rule as the catalog recommendations: not applied yet and nothing blocks it.</summary>
    private static bool CanRecommend(TweakStatus s) =>
        s.State is TweakState.NotApplied or TweakState.Partial or TweakState.RevertedByWindows && s.Blocks.Count == 0;

    /// <summary>
    /// Impact of a finding on the profile's goal; null = not shown in this profile. Catalog profiles keep the finding's
    /// own (gaming) impact unless listed; other profiles only show what they list.
    /// </summary>
    public static (bool Visible, int? Impact) Finding(UsageProfile profile, Finding f)
    {
        // Whether the PC is protected matters in every profile, and says nothing about its goal.
        if (f.Kind == FindingKind.Protection) return (true, null);
        if (profile.Findings.TryGetValue(f.Id, out var w)) return w < 0 ? (false, null) : (true, w);
        return profile.UsesCatalog ? (true, f.Impact) : (false, null);
    }

    /// <summary>
    /// The findings as this profile sees them: hidden ones removed, impact replaced by the profile's, effects replaced by
    /// the profile's goal outside the gaming profiles. Sorted like the engine sorts.
    /// </summary>
    /// <param name="states">The tweak states of the scan, to know which result this app itself caused (<see cref="IsOwnBoostOff"/>).</param>
    public static IReadOnlyList<Finding> Findings(UsageProfile profile, IEnumerable<Finding> findings, IEnumerable<TweakStatus>? states = null)
    {
        var ownBoostOff = !profile.UsesCatalog && states?.Any(IsOwnBoostOff) == true;
        var list = new List<Finding>();
        foreach (var f in findings)
        {
            var (visible, impact) = Finding(profile, f);
            if (!visible) continue;
            if (ownBoostOff && f is { Id: Optimizer.Core.Findings.Checks.TurboDisabledCheck.Id, IsProblem: true }
                && f.Params.GetValueOrDefault(Optimizer.Core.Findings.Checks.TurboDisabledCheck.Capped) is not "yes")
            {
                // Boost off alone: the user chose less noise in this app (a limit of the processor state is not the app's). It stays visible, for whoever forgot it, but it is no problem to fix.
                list.Add(f with { Status = FindingStatus.Info, Impact = 0, Effects = [] });
                continue;
            }
            // Critical findings (unstable microcode) stay critical in every profile that shows them.
            list.Add(f with
            {
                Impact = f.Kind == FindingKind.GameAccess ? null : impact,
                Effects = profile.UsesCatalog ? f.Effects : impact > 0 ? [profile.Goal] : [],
            });
        }
        return FindingEngine.Sort(list);
    }

    /// <summary>
    /// "Processor boost off" is on and this app made the change. In the gaming profiles the disabled boost stays a problem:
    /// it works against what the profile is for.
    /// </summary>
    private static bool IsOwnBoostOff(TweakStatus s) => s is { IsOn: true, HasBackup: true, Tweak.Id: "quiet.boostOff" };

    /// <summary>Problems this profile does not show (they matter for another profile).</summary>
    public static int HiddenProblems(UsageProfile profile, IEnumerable<Finding> findings) =>
        findings.Count(f => f.IsProblem && f.Kind != FindingKind.GameAccess && !Finding(profile, f).Visible);
}
