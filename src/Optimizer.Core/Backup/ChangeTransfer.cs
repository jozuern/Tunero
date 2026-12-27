using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Debloat;
using Optimizer.Core.Power;
using Optimizer.Core.Profiles;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Backup;

/// <summary>A start priority rule in a transfer file.</summary>
public sealed record TransferPriority(string Exe, CpuPriority Cpu, bool LowIo)
{
    /// <summary>Low memory priority (PagePriority); missing in files from 1.0.4 and older, which means off.</summary>
    public bool LowMemory { get; init; }
}

/// <summary>A service start type in a transfer file; applied only where this PC's rules for that service allow it.</summary>
public sealed record TransferService(string Name, ServiceStart Start);

/// <summary>
/// A value of the power plan: Windows' ids of the group and the setting, the side, and the number the plan stores. Written
/// only where the target's Windows has the setting and lists the value for it.
/// </summary>
public sealed record TransferPower(Guid Group, Guid Setting, bool Battery, uint Value);

/// <summary>A startup entry turned off, by its kind and name; only an entry this PC has is turned off, never deleted.</summary>
public sealed record TransferStartup(StartupKind Kind, string Name);

/// <summary>
/// The changes of one PC as a file, to apply them on another PC or after a reinstall. It holds only catalog tweak ids
/// and start priority rules (program name and class), never actions: a file can only select what this version of the
/// app offers, so a changed or foreign file cannot make the elevated app write anything else. Device tweaks, fixes of
/// findings and NVIDIA profiles belong to one PC and are left out. Three sections are opt-in when exporting: reviewed
/// apps that were removed (by their name in the app list; removing cannot be undone, so the import asks for them on
/// their own), service start types (applied only where the target's rules allow that change) and startup entries that
/// were turned off (by kind and name, only entries the target has). Two more are opt-in since 2.0: settings that were on
/// without a change of Tunero (<see cref="Existing"/>, catalog ids like <see cref="Tweaks"/>) and installed programs
/// (<see cref="Installed"/>, ids of the winget repository and nothing else: no name, no download address, no command).
/// The settings of the power plan (<see cref="Power"/>) bring numbers, which this PC's Windows has to accept for the setting.
/// A change whose number the user chose brings the number (<see cref="Values"/>), which the import checks against the
/// range of this version's catalog like any other number.
/// Older versions skip the sections they do not know, so the format stays 1.
/// </summary>
public sealed record TransferFile(
    string Kind,
    int Format,
    string AppVersion,
    string WindowsBuild,
    DateTimeOffset Created,
    IReadOnlyList<string> Tweaks,
    IReadOnlyList<TransferPriority> Priorities)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Apps { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<TransferService>? Services { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<TransferStartup>? Startup { get; init; }

    /// <summary>Catalog tweaks that were on without a change of Tunero (<see cref="ChangeTransfer.SetOutside"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Existing { get; init; }

    /// <summary>
    /// The number of every change that has one, by its id (<see cref="TweakDefinition.Value"/>). A change with another number
    /// than the recommended one stands only here and not in <see cref="Tweaks"/>: a version that does not know this section
    /// would set the recommended number for it, and so it leaves the change out instead.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, long>? Values { get; init; }

    /// <summary>The same for <see cref="Existing"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, long>? ExistingValues { get; init; }

    /// <summary>The name of a setup (<see cref="Setups.Setup"/>), which is a changes file otherwise; null in an export.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Setup { get; init; }

    /// <summary>The changes of <see cref="Tweaks"/> and those that stand only in <see cref="Values"/>.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> AllTweaks => Values is null ? Tweaks : [.. Tweaks.Union(Values.Keys, StringComparer.Ordinal)];

    /// <summary>Ids of installed programs in the winget repository. <see cref="Apps"/> are the removed ones.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Installed { get; init; }

    /// <summary>Settings of the power plan that were changed one by one (<see cref="ChangeTransfer.PowerSection"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<TransferPower>? Power { get; init; }

    /// <summary>The usage profile chosen on that PC, by its id.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Profile { get; init; }

    /// <summary>What the file holds, without the profile: a file with nothing else has nothing to move.</summary>
    [JsonIgnore]
    public int Count => AllTweaks.Count + Priorities.Count + (Apps?.Count ?? 0) + (Services?.Count ?? 0) + (Startup?.Count ?? 0)
        + (Existing ?? []).Union(ExistingValues?.Keys ?? [], StringComparer.Ordinal).Count() + (Installed?.Count ?? 0) + (Power?.Count ?? 0);
}

/// <summary>The opt-in sections chosen for an export (null: not chosen).</summary>
public sealed record ExportSections(IReadOnlyList<string>? Apps = null, IReadOnlyList<TransferService>? Services = null, IReadOnlyList<TransferStartup>? Startup = null)
{
    public IReadOnlyList<string>? Existing { get; init; }
    public IReadOnlyList<string>? Installed { get; init; }
    public IReadOnlyList<TransferPower>? Power { get; init; }

    /// <summary>The numbers in place on this PC, by tweak id (<see cref="ChangeTransfer.ValuesOf"/>).</summary>
    public IReadOnlyDictionary<string, long>? Values { get; init; }
}

/// <summary>What the target PC has, read only when the file brings a section: its services, startup entries and the reviewed apps it could remove.</summary>
public sealed record TransferTargets(IReadOnlyList<ServiceRow>? Services, IReadOnlyList<StartupEntry>? Startup, IReadOnlyList<DebloatItem>? Apps)
{
    /// <summary>The app list of Install and update: what the file names from it was reviewed, everything else was not.</summary>
    public AppCatalog? AppList { get; init; }

    /// <summary>Ids of the installed programs as winget and the app list see them; null when this PC has no winget to install with.</summary>
    public IReadOnlySet<string>? InstalledIds { get; init; }

    /// <summary>The active power plan of this PC; null when it was not read.</summary>
    public PowerPlan? Power { get; init; }

    public ProfileCatalog? Profiles { get; init; }

    /// <summary>The profile chosen on this PC.</summary>
    public string? CurrentProfile { get; init; }

    /// <summary>The numbers in place on this PC, by tweak id: a change that is on with another number than the file's is taken too.</summary>
    public IReadOnlyDictionary<string, long>? Values { get; init; }
}

/// <summary>Why an import leaves an entry of the file out.</summary>
public enum SkipReason
{
    AlreadySet,
    /// <summary>The change does not apply to this PC (<see cref="SkippedEntry.WhyNot"/> says why).</summary>
    NotForThisPc,
    /// <summary>This PC has no such service, startup entry or app.</summary>
    NotOnThisPc,
    /// <summary>This PC has it, and Tunero's rules do not allow the change here.</summary>
    NotAllowed,
    /// <summary>The organization that manages this PC, or another tool on it, set the policy (<see cref="TweakEngine.IsLeftToPolicy"/>).</summary>
    SetByPolicy,
    /// <summary>This version does not know the id.</summary>
    Unknown,
    /// <summary>winget is missing, so nothing can be installed.</summary>
    NoWinget,
    /// <summary>The file names a number that this version does not set for the change.</summary>
    ValueNotAllowed,
}

/// <summary>What an entry of the file is about.</summary>
public enum TransferPart { Change, Priority, Service, Startup, RemovedApp, InstalledApp, Profile, PowerSetting }

/// <summary>An entry an import leaves out, by name. <paramref name="Name"/> is the file's own text where this PC has no name for it.</summary>
public sealed record SkippedEntry(TransferPart Part, string Name, SkipReason Reason)
{
    /// <summary>The change, when this version knows it: its title is the name to show.</summary>
    public TweakDefinition? Tweak { get; init; }

    public NotApplicableReason? WhyNot { get; init; }
}

/// <summary>A program to install. Not <paramref name="Reviewed"/>: only its id is known, it is not on the app list.</summary>
public sealed record ImportApp(AppEntry App, bool Reviewed);

/// <summary>What an import would do on this PC.</summary>
/// <param name="Together">Each with the number of the file, where it has one (<see cref="TweakDefinition.WithValue"/>).</param>
public sealed record ImportPlan(
    IReadOnlyList<TweakDefinition> Together,
    IReadOnlyList<TweakDefinition> OneByOne,
    int AlreadyOn,
    int NotForThisPc,
    int Unknown)
{
    /// <summary>Reviewed apps the file lists as removed that this PC has and may remove: the import asks for them on their own.</summary>
    public IReadOnlyList<DebloatItem> Apps { get; init; } = [];

    /// <summary>Programs of the file that this PC does not have.</summary>
    public IReadOnlyList<ImportApp> Install { get; init; } = [];

    /// <summary>The file's profile, when this PC offers it and has another one chosen.</summary>
    public UsageProfile? Profile { get; init; }

    /// <summary>The changes that were on in the other PC without Tunero, by id: listed apart.</summary>
    public IReadOnlySet<string> Existing { get; init; } = new HashSet<string>();

    /// <summary>The active power plan as it was read for the file's settings: the values in place now, and what the new ones mean.</summary>
    public PowerPlan? Power { get; init; }

    /// <summary>What is left out, by name and reason; the counts sum it up.</summary>
    public IReadOnlyList<SkippedEntry> Skipped { get; init; } = [];

    /// <summary>How many of them are left as a policy of the organization or another tool set them.</summary>
    public int SetByPolicy => Skipped.Count(s => s.Reason == SkipReason.SetByPolicy);

    public bool IsEmpty => Together.Count == 0 && OneByOne.Count == 0 && Apps.Count == 0 && Install.Count == 0 && Profile is null;
}

public static partial class ChangeTransfer
{
    public const string FileKind = "pcoptimizer-changes";
    public const int CurrentFormat = 1;
    public const string Extension = ".tunero.json";

    /// <summary>What the import dialog lists: every .json, so files saved before the rename (".pcoptimizer.json") still show.</summary>
    public const string ImportPattern = ".json";

    /// <summary>A transfer file is a few kilobytes; anything larger is not one.</summary>
    public const long MaxFileBytes = 1024 * 1024;

    private const int MaxEntries = 2000;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._\-]{0,119}$")]
    private static partial Regex IdRegex();

    /// <summary>
    /// A service key name as Windows allows it (CreateService: at most 256 characters, no slash or backslash), so a
    /// third-party name with a space ("Rockstar Service") exports and imports. The name is only compared with the
    /// services this PC has; it never becomes a path.
    /// </summary>
    public static bool IsServiceName(string? name) =>
        name is { Length: > 0 and <= 256 } && !name.Any(c => c is '/' or '\\' || char.IsControl(c));

    /// <summary>
    /// The states an export carries: on, on after the restart, and partly in place, because a newer version of this app sets
    /// one more value. The import sets all of it on the other PC. It asks only for what is fully on there, so it adds the rest.
    /// </summary>
    public static IReadOnlySet<string> Exportable(IEnumerable<TweakStatus> states) =>
        states.Where(s => s.State is TweakState.Applied or TweakState.PendingRestart or TweakState.Partial).Select(s => s.Tweak.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The settings that are on although Tunero has no change to undo for them: set in Windows, by a script or by another
    /// tool. One that only reads as on because Windows ships it that way is left out (<paramref name="compare"/>, see
    /// <see cref="TweakEngine.CompareWithDefault"/>). <c>Unsure</c>: how many of them may be Windows' own, because no source
    /// states the default.
    /// </summary>
    public static (IReadOnlyList<string> Ids, int Unsure) SetOutside(IEnumerable<TweakStatus> states, Func<TweakDefinition, DefaultMatch> compare)
    {
        var found = states.Where(s => s is { State: TweakState.Applied, HasBackup: false, Tweak.Hidden: false })
            .Select(s => (s.Tweak.Id, Match: compare(s.Tweak))).Where(x => x.Match != DefaultMatch.Same).ToList();
        return (found.Select(x => x.Id).Order(StringComparer.Ordinal).ToList(), found.Count(x => x.Match == DefaultMatch.Unknown));
    }

    /// <summary>The numbers in place, for an export and for the comparison with a file: of every tweak that is on and has one.</summary>
    public static IReadOnlyDictionary<string, long> ValuesOf(IEnumerable<TweakStatus> states) =>
        states.Where(s => s.CurrentValue is { } now && s.Tweak.Value?.Accepts(now) == true).ToDictionary(s => s.Tweak.Id, s => s.CurrentValue!.Value, StringComparer.Ordinal);

    /// <summary>
    /// A name from a file as it may be shown: without characters that are not seen or turn the text around, and not longer
    /// than a line.
    /// </summary>
    public static string Shown(string name)
    {
        var text = new string([.. name.Where(c => char.GetUnicodeCategory(c) is not (System.Globalization.UnicodeCategory.Control
            or System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator))]).Trim();
        return text.Length > 80 ? text[..80] : text;
    }

    /// <summary>The change of a file's id in this version's catalog; "default.x" is x set back to the Windows default.</summary>
    public static TweakDefinition? Resolve(TweakCatalog catalog, string id) =>
        WindowsDefaults.IsDefaultId(id)
            ? catalog.Get(id[WindowsDefaults.Prefix.Length..]) is { Hidden: false } t ? WindowsDefaults.Build(t) : null
            : catalog.Get(id) is { Hidden: false } own ? own : null;

    /// <summary>
    /// The file for the catalog tweaks this app changed and that are on now (<paramref name="backedUp"/> and
    /// <paramref name="applied"/>, see <see cref="Exportable"/>), and the start priority rules this app offers. Returns the
    /// file and how many changes were left out because they belong to this PC only.
    /// </summary>
    /// <param name="profile">The profile chosen on this PC; null when none was chosen.</param>
    public static (TransferFile File, int PcSpecific) Create(IEnumerable<string> backedUp, IReadOnlySet<string> applied, TweakCatalog catalog,
        IEnumerable<PriorityRule> priorities, string appVersion, string windowsBuild, ExportSections? sections = null, string? profile = null)
    {
        var tweaks = new List<string>();
        var pcSpecific = 0;
        foreach (var id in backedUp.Distinct(StringComparer.Ordinal))
        {
            if (id.StartsWith("priority.", StringComparison.Ordinal)) continue;
            if (Resolve(catalog, id) is not null && applied.Contains(id)) tweaks.Add(id);
            // Service, startup and power plan changes travel in their sections when chosen; everything else run-time stays here.
            else if (catalog.Get(id) is null && !(sections?.Services is not null && id.StartsWith("service.start.", StringComparison.Ordinal))
                     && !(sections?.Startup is not null && id.StartsWith("startup.off.", StringComparison.Ordinal))
                     && !(sections?.Power is not null && PowerSettings.IsOwn(id))) pcSpecific++;
        }
        var rules = priorities.Where(r => r.Cpu is not null && ProgramPriority.IsValidExe(r.Exe))
            .Select(r => new TransferPriority(r.Exe, r.Cpu!.Value, r.LowIo) { LowMemory = r.LowMemory }).ToList();
        tweaks.Sort(StringComparer.Ordinal);
        var existing = sections?.Existing?.Except(tweaks, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var (plain, values) = Split(tweaks);
        var (plainExisting, existingValues) = existing is null ? (null, null) : Split(existing);
        return (new TransferFile(FileKind, CurrentFormat, appVersion, windowsBuild, DateTimeOffset.Now, plain, rules)
        {
            Values = values,
            ExistingValues = existingValues,
            Apps = sections?.Apps?.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList(),
            Services = sections?.Services?.DistinctBy(s => s.Name.ToLowerInvariant()).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            Startup = sections?.Startup?.Distinct().OrderBy(s => s.Kind).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            Existing = plainExisting,
            Installed = sections?.Installed?.Where(Winget.IsSafeId).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList(),
            Power = sections?.Power?.DistinctBy(p => (p.Group, p.Setting, p.Battery)).OrderBy(p => p.Group).ThenBy(p => p.Setting).ThenBy(p => p.Battery).ToList(),
            Profile = profile,
        }, pcSpecific);

        (List<string> Plain, IReadOnlyDictionary<string, long>? Values) Split(List<string> ids)
        {
            var numbers = new SortedDictionary<string, long>(StringComparer.Ordinal);
            foreach (var id in ids)
                if (sections?.Values?.TryGetValue(id, out var number) == true && catalog.Get(id)?.Value?.Accepts(number) == true) numbers[id] = number;
            return (ids.Where(id => !numbers.TryGetValue(id, out var number) || catalog.Get(id)!.RecommendedValue == number).ToList(), numbers.Count > 0 ? numbers : null);
        }
    }

    /// <summary>The removed apps section: the app list's names of the removed packages (only reviewed apps).</summary>
    public static IReadOnlyList<string> AppSection(IEnumerable<RemovedApp> removed, AppxCatalog catalog) =>
        removed.SelectMany(r => catalog.Apps.Where(e => e.Matches(r.Name)).Select(e => e.Name)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The services section: the start types this app set and that are in place now (<paramref name="applied"/>).</summary>
    public static IReadOnlyList<TransferService> ServiceSection(IEnumerable<TweakDefinition> applied) =>
        applied.Where(t => t.Id.StartsWith("service.start.", StringComparison.Ordinal))
            .SelectMany(t => t.Actions.OfType<ServiceAction>()).Where(a => IsServiceName(a.Name)).Select(a => new TransferService(a.Name, a.StartType)).ToList();

    /// <summary>The startup section: the entries this app turned off and that are still off (<paramref name="applied"/>).</summary>
    public static IReadOnlyList<TransferStartup> StartupSection(IEnumerable<TweakDefinition> applied) =>
        applied.Where(t => t.Id.StartsWith("startup.off.", StringComparison.Ordinal) && t.Subject is { Length: > 0 })
            .Select(t => Enum.TryParse<StartupKind>(t.Id.Split('.')[2], ignoreCase: true, out var kind) ? new TransferStartup(kind, t.Subject!) : null)
            .OfType<TransferStartup>().ToList();

    /// <summary>
    /// The power plan section: the settings changed one by one that are in place now (<paramref name="applied"/>), those of
    /// Power and sleep too. On the other PC they go into the plan that is active there.
    /// </summary>
    public static IReadOnlyList<TransferPower> PowerSection(IEnumerable<TweakDefinition> applied) =>
        applied.Where(t => PowerSettings.IsOwn(t.Id)).SelectMany(t => t.Actions.OfType<PowerSettingAction>())
            .SelectMany(a => new[] { a.Ac is { } mains ? new TransferPower(a.GroupId, a.SettingId, false, mains) : null, a.Dc is { } battery ? new TransferPower(a.GroupId, a.SettingId, true, battery) : null })
            .OfType<TransferPower>().ToList();

    public static string Serialize(TransferFile file) => JsonSerializer.Serialize(file, Json);

    /// <summary>
    /// Reads a transfer file the user picked (the window's Import, <c>--apply</c>): null when it is larger than
    /// <see cref="MaxFileBytes"/> or not a valid one. The size is checked on the same stream that is read, so a link to a
    /// larger file cannot get past it.
    /// </summary>
    public static async Task<TransferFile?> ReadFileAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        if (stream.Length > MaxFileBytes) return null;
        using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        return Parse(await reader.ReadToEndAsync());
    }

    /// <summary>Reads a transfer file; null when it is not one, is from a newer format, or holds anything invalid.</summary>
    public static TransferFile? Parse(string text)
    {
        if (text.Length > MaxFileBytes) return null;
        TransferFile? file;
        try
        {
            file = JsonSerializer.Deserialize<TransferFile>(text, Json);
        }
        catch (JsonException)
        {
            return null;
        }
        if (file is null || file.Kind != FileKind || file.Format is < 1 or > CurrentFormat) return null;
        if (file.Tweaks is null || file.Priorities is null || file.Count > MaxEntries) return null;
        if (file.Tweaks.Any(id => id is null || !IdRegex().IsMatch(id))) return null;
        if (file.Existing?.Any(id => id is null || !IdRegex().IsMatch(id)) == true) return null;
        if ((file.Values?.Keys ?? []).Concat(file.ExistingValues?.Keys ?? []).Any(id => !IdRegex().IsMatch(id))) return null;
        if (file.Apps?.Any(a => a is null || !IdRegex().IsMatch(a)) == true) return null;
        if (file.Installed?.Any(a => a is null || !Winget.IsSafeId(a)) == true) return null;
        if (file.Profile is { } profile && !IdRegex().IsMatch(profile)) return null;
        if (file.Setup is { Length: > 200 }) return null;
        if (file.Services?.Any(s => s is null || !IsServiceName(s.Name) || !Enum.IsDefined(s.Start)) == true) return null;
        if (file.Startup?.Any(s => s is null || !Enum.IsDefined(s.Kind) || s.Name is not { Length: > 0 and <= 260 } || s.Name.Any(char.IsControl)) == true) return null;
        if (file.Power?.Any(p => p is null) == true) return null;
        if (file.Priorities.Any(p => p is null || p.Exe is null || !ProgramPriority.IsValidExe(p.Exe) || !Enum.IsDefined(p.Cpu))) return null;
        return file;
    }

    /// <summary>
    /// Sorts the file's changes for this PC: what can be applied together after one confirmation (the same rules as
    /// Apply recommended), what needs its own confirmation (previews, Expert, anti-cheat sensitive, boot-critical), and
    /// what is skipped because it is on already, does not apply here or is unknown to this version (<see cref="ImportPlan.Skipped"/>).
    /// </summary>
    /// <param name="targets">What this PC has for the file's sections; without it the sections count as not for this PC.</param>
    /// <param name="leftToPolicy">Asks the engine, which refuses such a change anyway (<see cref="TweakEngine.IsLeftToPolicy"/>): here the plan names it before.</param>
    public static ImportPlan Plan(TransferFile file, TweakCatalog catalog, Facts facts, IReadOnlySet<string> applied, TransferTargets? targets = null,
        Func<TweakDefinition, bool>? leftToPolicy = null)
    {
        var together = new List<TweakDefinition>();
        var oneByOne = new List<TweakDefinition>();
        var skipped = new List<SkippedEntry>();
        void Skip(TransferPart part, string name, SkipReason reason, TweakDefinition? tweak = null) =>
            skipped.Add(new SkippedEntry(part, Shown(name), reason) { Tweak = tweak, WhyNot = reason == SkipReason.NotForThisPc && tweak is not null ? TweakEngine.WhyNotApplicable(tweak, facts) : null });
        void Take(TweakDefinition t) => (t.IsBatchSafe ? together : oneByOne).Add(t);
        void Add(TweakDefinition t, TransferPart part, long? number = null)
        {
            if (number is { } asked && t.Value?.Accepts(asked) != true)
            {
                Skip(part, t.Subject ?? t.Id, SkipReason.ValueNotAllowed, t);
                return;
            }
            if (applied.Contains(t.Id) && (number is null || targets?.Values?.TryGetValue(t.Id, out var now) == true && now == number)) Skip(part, t.Subject ?? t.Id, SkipReason.AlreadySet, t);
            else if (!TweakEngine.AppliesTo(t, facts)) Skip(part, t.Subject ?? t.Id, SkipReason.NotForThisPc, t);
            else if (leftToPolicy?.Invoke(t) == true) Skip(part, t.Subject ?? t.Id, SkipReason.SetByPolicy, t);
            // The change carries its number. Without one in the file the recommended number was meant: older versions had no other.
            else Take((number ?? t.RecommendedValue) is { } writes ? t.WithValue(writes) : t);
        }
        var tweaks = file.AllTweaks.ToHashSet(StringComparer.Ordinal);
        var existing = (file.Existing ?? []).Concat(file.ExistingValues?.Keys ?? []).Where(id => !tweaks.Contains(id)).ToHashSet(StringComparer.Ordinal);
        foreach (var id in file.AllTweaks.Concat(existing).Distinct(StringComparer.Ordinal))
        {
            if (Resolve(catalog, id) is { } t)
                Add(t, TransferPart.Change, file.Values?.TryGetValue(id, out var own) == true ? own : file.ExistingValues?.TryGetValue(id, out var outside) == true ? outside : null);
            else Skip(TransferPart.Change, id, SkipReason.Unknown);
        }
        foreach (var p in file.Priorities.DistinctBy(p => p.Exe.ToLowerInvariant()))
            Add(ProgramPriority.Tweak(p.Exe, p.Cpu, p.LowIo, p.LowMemory), TransferPart.Priority);
        // Services: only a change this PC's rules allow for the service (ServiceManager.Change), else it is not for this PC.
        foreach (var s in file.Services ?? [])
        {
            var row = targets?.Services?.FirstOrDefault(r => string.Equals(ServiceManager.BaseName(r.Name), s.Name, StringComparison.OrdinalIgnoreCase)
                                                             || string.Equals(r.Name, s.Name, StringComparison.OrdinalIgnoreCase));
            if (row is null) Skip(TransferPart.Service, s.Name, SkipReason.NotOnThisPc);
            else if (row.Start == s.Start) Skip(TransferPart.Service, row.DisplayName, SkipReason.AlreadySet);
            else if (ServiceManager.Change(row, s.Start) is { } t) Take(t);
            else Skip(TransferPart.Service, row.DisplayName, SkipReason.NotAllowed);
        }
        // Startup entries: turned off where this PC has the same entry; never deleted. A service follows the Startup
        // page's rule: not one of Windows' own that the service catalog keeps read-only (Dhcp, the firewall).
        foreach (var s in file.Startup ?? [])
        {
            var entry = targets?.Startup?.FirstOrDefault(e => e.Kind == s.Kind && string.Equals(e.Name, s.Name, StringComparison.OrdinalIgnoreCase));
            if (entry is null) Skip(TransferPart.Startup, s.Name, SkipReason.NotOnThisPc);
            else if (entry.Kind == StartupKind.Service
                     && targets?.Services?.FirstOrDefault(r => string.Equals(r.Name, entry.Target, StringComparison.OrdinalIgnoreCase)) is not { Edit: not ServiceEdit.ReadOnly })
                Skip(TransferPart.Startup, entry.Name, SkipReason.NotAllowed);
            else if (entry.Enabled == false) Skip(TransferPart.Startup, entry.Name, SkipReason.AlreadySet);
            else if (StartupTweaks.Set(entry, enabled: false) is { } t) Take(t);
            else Skip(TransferPart.Startup, entry.Name, SkipReason.NotAllowed);
        }
        // Power plan: a setting this Windows has and a value it lists for it. One with a consequence people do not expect
        // (no password after sleep) is asked for on its own.
        foreach (var p in (file.Power ?? []).DistinctBy(p => (p.Group, p.Setting, p.Battery)))
        {
            if (targets?.Power?.Find(p.Group, p.Setting) is not { } setting)
            {
                Skip(TransferPart.PowerSetting, p.Setting.ToString(), SkipReason.NotOnThisPc);
                continue;
            }
            var t = PowerSettings.Tweak(setting, p.Battery, p.Value);
            if (setting.Side(p.Battery).ByPolicy) Skip(TransferPart.PowerSetting, setting.Info.Name, SkipReason.SetByPolicy, t);
            else if (setting.Side(p.Battery).Now == p.Value) Skip(TransferPart.PowerSetting, setting.Info.Name, SkipReason.AlreadySet, t);
            else if (t is null) Skip(TransferPart.PowerSetting, setting.Info.Name, SkipReason.NotAllowed);
            else if (PowerSettings.CautionsOf(t).Count > 0) oneByOne.Add(t);
            else Take(t);
        }
        // Apps: reviewed ones this PC has and may remove (no guard against it); the rest is gone already or not offered here.
        var wanted = (file.Apps ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var apps = targets?.Apps?.Where(i => i.BlockKey is null && wanted.Contains(i.Entry.Name)).ToList() ?? [];
        foreach (var name in wanted.Where(name => !apps.Any(a => string.Equals(a.Entry.Name, name, StringComparison.OrdinalIgnoreCase))))
            Skip(TransferPart.RemovedApp, name, targets?.Apps?.Any(i => string.Equals(i.Entry.Name, name, StringComparison.OrdinalIgnoreCase)) == true ? SkipReason.NotAllowed : SkipReason.NotOnThisPc);
        // Programs to install: the app list's own entry where the id is on it (its scope and installer were reviewed), else the
        // bare id, which the user sees and has to tick.
        var install = new List<ImportApp>();
        foreach (var id in (file.Installed ?? []).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var listed = targets?.AppList?.Apps.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
            if (targets?.InstalledIds is not { } here) Skip(TransferPart.InstalledApp, listed?.Name ?? id, SkipReason.NoWinget);
            else if (here.Contains(id)) Skip(TransferPart.InstalledApp, listed?.Name ?? id, SkipReason.AlreadySet);
            else install.Add(listed is not null ? new ImportApp(listed, true) : new ImportApp(new AppEntry { Id = id, Name = id }, false));
        }
        UsageProfile? profile = null;
        if (file.Profile is { } wantedProfile && targets?.Profiles is { } profiles)
        {
            var known = profiles.Profiles.FirstOrDefault(p => string.Equals(p.Id, wantedProfile, StringComparison.OrdinalIgnoreCase));
            if (known is null) Skip(TransferPart.Profile, wantedProfile, SkipReason.Unknown);
            else if (!known.IsAvailable(facts)) Skip(TransferPart.Profile, known.Id, SkipReason.NotForThisPc);
            else if (known.Id == targets.CurrentProfile) Skip(TransferPart.Profile, known.Id, SkipReason.AlreadySet);
            else profile = known;
        }
        return new ImportPlan(together, oneByOne, skipped.Count(s => s.Reason == SkipReason.AlreadySet),
            skipped.Count(s => s.Reason is SkipReason.NotForThisPc or SkipReason.NotOnThisPc or SkipReason.NotAllowed or SkipReason.NoWinget or SkipReason.ValueNotAllowed),
            skipped.Count(s => s.Reason == SkipReason.Unknown))
        {
            Apps = apps,
            Install = [.. install.OrderBy(i => !i.Reviewed).ThenBy(i => i.App.Name, StringComparer.OrdinalIgnoreCase)],
            Profile = profile,
            Existing = existing,
            Power = targets?.Power,
            Skipped = skipped,
        };
    }
}
