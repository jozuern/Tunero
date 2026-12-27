using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Findings.Checks;

/// <summary>
/// Game access panel: anti-cheat readiness, shown separately from ⚡. Read-only; never advises
/// disabling VT-x/SVM/VT-d/IOMMU. Requirements per anti-cheat come from anticheat.json: "required" parts block games
/// when missing (Problem), "sometimes" parts are enforced only in some modes or rollout waves (Info). The status follows the
/// installed anti-cheats; the facts have a row for every one Tunero knows, so a PC can be judged before the first install.
/// </summary>
public sealed class GameAccessCheck : IFindingCheck
{
    public const string Id = "G.access";
    public IReadOnlyList<string> DocIds => [Id];

    /// <summary>Requirement ids used in anticheat.json.</summary>
    public static readonly string[] Parts = ["uefi", "secureBoot", "tpm2", "hvci", "vbs", "iommu"];

    /// <summary>The minimum every strict kernel anti-cheat asks for.</summary>
    private static readonly string[] Baseline = ["uefi", "secureBoot", "tpm2"];

    /// <summary>FACEIT refused to run beside older versions of the sensor driver PawnIO; its developer says 2.1.0 fixed that.</summary>
    public static readonly Version PawnIoForFaceit = new(2, 1, 0);

    /// <summary>An installed PawnIO older than <see cref="PawnIoForFaceit"/>; null when there is none, or its version is not known.</summary>
    internal static string? OldPawnIo(HardwareProfile p) => p.Extras?.Programs
        .FirstOrDefault(x => x.Name.StartsWith("PawnIO", StringComparison.OrdinalIgnoreCase) && Version.TryParse(x.Version, out var v) && v < PawnIoForFaceit)?.Version;

    /// <summary>
    /// One anti-cheat's row: what it requires and this PC lacks, else ready, with what it can ask for besides and what Windows
    /// does not report.
    /// </summary>
    public static Fact Readiness(FirmwareInfo? fw, AntiCheatSignature a)
    {
        static string Names(IEnumerable<string> parts) => Docs.Labels.PartList([.. parts.Select(x => $"@part.{x}")]);
        var r = Games.AntiCheatReadiness.OfParts(fw, a);
        var values = new List<string>();
        if (r.Missing.Count > 0) values.Add(Docs.Labels.Compose("accessMissing", Names(r.Missing)));
        if (r.TurnOff.Count > 0) values.Add(Docs.Labels.Compose("accessBlocked", Names(r.TurnOff)));
        if (r.State == Games.ReadinessState.Ready) values.Add(r.SometimesMissing.Count == 0 ? "@accessReady" : Docs.Labels.Compose("accessReadyMore", Names(r.SometimesMissing)));
        List<string> unknown = [.. r.Unread, .. r.SometimesUnread];
        if (unknown.Count > 0) values.Add(Docs.Labels.Compose("accessNotReported", Names(unknown)));
        return new Fact($"fact.antiCheat.{a.Id}", Docs.Labels.List(values));
    }

    public static TriState PartState(FirmwareInfo? fw, string part)
    {
        if (fw is null) return TriState.Unknown;
        return part switch
        {
            "uefi" => fw.IsUefi ? TriState.Yes : TriState.No,
            "secureBoot" => fw.SecureBoot,
            // A TPM 2.0 that Windows reports as not ready (disabled or not provisioned) cannot be relied on: unknown, not yes.
            "tpm2" => fw.TpmPresent switch
            {
                // A version that could not be read is unknown too: only a TPM known to be 1.x is not a TPM 2.0.
                TriState.Yes => fw.TpmSpecVersion?.TrimStart() switch
                {
                    ['2', ..] => fw.TpmReady == TriState.No ? TriState.Unknown : TriState.Yes,
                    ['1', ..] => TriState.No,
                    _ => TriState.Unknown,
                },
                TriState.No => TriState.No,
                _ => TriState.Unknown,
            },
            // VbsStatus < 0: Win32_DeviceGuard could not be read, so memory integrity is unknown, not off.
            "hvci" => fw.VbsStatus < 0 ? TriState.Unknown : fw.HvciRunning ? TriState.Yes : TriState.No,
            "vbs" => fw.VbsStatus switch { 2 => TriState.Yes, < 0 => TriState.Unknown, _ => TriState.No },
            "iommu" => fw.Iommu,
            // No requirement: it has to be off for some.
            "stackProtection" => fw.StackProtection,
            _ => TriState.Unknown,
        };
    }

    /// <summary>
    /// An installed anti-cheat that restricts boards of this maker until the BIOS is updated, and a BIOS from before the
    /// makers fixed it. The maker's own list names the models, so this is only a hint. Not for laptops: the lists are about boards.
    /// </summary>
    internal static bool BoardFirmwareOutdated(HardwareProfile p, AntiCheatSignature sig, CatalogData c) =>
        !p.IsLaptop && sig.BoardFirmware is { } rule && p.Firmware?.BiosDate < rule.Before &&
        c.Bios.NormalizeVendor(p.Firmware.BoardManufacturer) is { } vendor && rule.Vendors.Contains(vendor);

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        var fw = p.Firmware;
        // Null: the software could not be read, so whether an anti-cheat is installed is unknown.
        var installed = p.Software?.AntiCheats ?? [];
        var signatures = installed
            .Select(a => (Presence: a, Sig: c.AntiCheat.AntiCheats.FirstOrDefault(s => s.Id == a.Id)))
            .Where(x => x.Sig is not null)
            .ToList();

        static string Tri(TriState t) => t switch { TriState.Yes => "@yes", TriState.No => "@no", _ => "@unknown" };

        // Missing parts per installed anti-cheat.
        var missingRequired = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var missingSometimes = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var unknownRequired = false;
        foreach (var (presence, sig) in signatures)
        {
            foreach (var part in sig!.Required)
            {
                var state = PartState(fw, part);
                if (state == TriState.No) Add(missingRequired, part, presence.DisplayName);
                else if (state == TriState.Unknown) unknownRequired = true;
            }
            foreach (var part in sig.Sometimes.Where(part => PartState(fw, part) == TriState.No))
                Add(missingSometimes, part, presence.DisplayName);
        }

        // Baseline for strict kernel anti-cheats when none (or only lenient ones) is installed.
        var baselineParts = Baseline.Select(part => PartState(fw, part)).ToList();
        var baseline = baselineParts.Contains(TriState.No) ? TriState.No : baselineParts.Contains(TriState.Unknown) ? TriState.Unknown : TriState.Yes;

        FindingStatus status;
        string? variant = null;
        if (missingRequired.Count > 0) status = FindingStatus.Problem;
        else if (unknownRequired) status = FindingStatus.Unknown;
        else if (missingSometimes.Count > 0) { status = FindingStatus.Info; variant = "sometimes"; }
        else if (signatures.Any(x => x.Sig!.Required.Count > 0)) status = FindingStatus.Ok;
        else status = baseline switch
        {
            TriState.Yes => p.Software is null ? FindingStatus.Unknown : FindingStatus.Ok,
            TriState.No => FindingStatus.Info,
            _ => FindingStatus.Unknown,
        };
        if (status == FindingStatus.Info && variant is null) variant = "baseline";
        // Not a missing security feature, but the anti-cheat does not start either until the driver is updated or gone.
        var oldPawnIo = installed.Any(a => a.Id == "faceit") ? OldPawnIo(p) : null;
        if (oldPawnIo is not null && status is FindingStatus.Ok or FindingStatus.Info) (status, variant) = (FindingStatus.Info, "pawnIo");
        // Everything looks on, and the game can still refuse to start.
        var boardFirmware = signatures.Any(x => BoardFirmwareOutdated(p, x.Sig!, c));
        if (boardFirmware && status == FindingStatus.Ok) (status, variant) = (FindingStatus.Info, "boardFirmware");
        if (status == FindingStatus.Ok && installed.Count == 0) variant = "none"; // no anti-cheat installed, baseline on

        var parameters = new Dictionary<string, string>
        {
            ["antiCheats"] = string.Join(", ", installed.Select(a => a.DisplayName)),
            ["mbr"] = fw?.StartsFromMbr == true ? "yes" : "",
            ["pawnIo"] = oldPawnIo ?? "",
            ["boardFirmware"] = boardFirmware ? "yes" : "",
            ["board"] = fw?.Board ?? "",
            ["biosDate"] = fw?.BiosDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "",
        };
        foreach (var (presence, sig) in signatures)
        {
            parameters[presence.Id] = "yes";
            // Catalog entries not yet checked against the vendor's own documentation say so on the page.
            if (!sig!.Verified) parameters[$"unverified_{presence.Id}"] = "yes";
        }
        AddSteps(parameters, missingRequired.Keys, missingSometimes.Keys, signatures.SelectMany(x => x.Sig!.Required), signatures.SelectMany(x => x.Sig!.Sometimes), p);
        // A new BIOS can make Windows ask for the recovery key like a changed setting.
        if (boardFirmware) parameters["biosStep"] = "yes";

        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.GameAccess,
            Status = status,
            Variant = variant,
            Impact = null,
            Effects = [Effect.Prerequisite],
            Facts =
            [
                new("fact.uefi", fw is null ? "@unknown" : fw.IsUefi ? "@yes" : "@no"),
                new("fact.secureBoot", fw is null ? "@unknown" : Tri(fw.SecureBoot)),
                new("fact.tpm", fw is null ? "@unknown" : fw.TpmPresent == TriState.Yes ? fw.TpmSpecVersion ?? "@unknown" : Tri(fw.TpmPresent)),
                new("fact.tpmReady", fw is null ? "@unknown" : Tri(fw.TpmReady)),
                new("fact.vbs", fw is null ? "@unknown" : fw.VbsStatus switch { 2 => "@running", 1 => "@configured", 0 => "@off", _ => "@unknown" }),
                new("fact.hvci", fw is null || fw.VbsStatus < 0 ? "@unknown" : fw.HvciRunning ? "@running" : "@off"),
                new("fact.iommu", fw?.Iommu switch { TriState.Yes => "@available", TriState.No => "@iommuOff", _ => "@unknown" }),
                new("fact.systemDiskStyle", FactValues.PartitionStyle(fw?.SystemDiskPartitionStyle)),
                new("fact.antiCheats", p.Software is null ? "@unknown" : installed.Count == 0 ? "@none" : string.Join(", ", installed.Select(a => a.DisplayName))),
                // The installed ones first, then the others: the answer before an install or an event on a borrowed PC.
                .. c.AntiCheat.AntiCheats.OrderByDescending(a => installed.Any(i => i.Id == a.Id)).Select(a => Readiness(fw, a)),
                .. oldPawnIo is null ? (Fact[])[] : [new("fact.pawnIo", oldPawnIo)],
                .. boardFirmware ? [new Fact("fact.bios", FactValues.Bios(fw))] : (Fact[])[],
                .. missingRequired.Select(kv => new Fact($"fact.required.{kv.Key}", string.Join(", ", kv.Value))),
                .. missingSometimes.Select(kv => new Fact($"fact.sometimes.{kv.Key}", string.Join(", ", kv.Value))),
            ],
            Params = parameters,
        };
    }

    /// <summary>
    /// What the page needs to show only the steps for this PC: "missing_x" for a part that is off, "unread_x" for one Windows
    /// did not report, and the parts' names for its first sentence ("missing" and "unread" are required, "optional" is only
    /// asked for in some games or modes). Without an installed anti-cheat that asks for anything that is off, the parts every
    /// strict one asks for stand in.
    /// </summary>
    private static void AddSteps(Dictionary<string, string> parameters, IEnumerable<string> missingRequired, IEnumerable<string> missingSometimes,
        IEnumerable<string> required, IEnumerable<string> sometimes, HardwareProfile p)
    {
        TriState State(string part) => PartState(p.Firmware, part);
        var needed = required.ToHashSet(StringComparer.Ordinal);
        var missing = missingRequired.ToHashSet(StringComparer.Ordinal);
        if (needed.Count == 0 && !missingSometimes.Any())
        {
            needed.UnionWith(Baseline);
            missing.UnionWith(Baseline.Where(part => State(part) == TriState.No));
        }
        var optional = missingSometimes.Where(part => !missing.Contains(part)).ToHashSet(StringComparer.Ordinal);
        // Secure Boot only works on a PC that starts with UEFI, also where the anti-cheat does not say so. Turned on alone, it
        // would end the start of Windows from a drive with MBR.
        if (State("uefi") == TriState.No && missing.Contains("secureBoot"))
        {
            missing.Add("uefi");
            optional.Remove("uefi");
        }
        else if (State("uefi") == TriState.No && optional.Contains("secureBoot")) optional.Add("uefi");
        var unread = needed.Where(part => State(part) == TriState.Unknown).ToHashSet(StringComparer.Ordinal);

        foreach (var part in missing.Concat(optional)) parameters[$"missing_{part}"] = "yes";
        foreach (var part in unread.Concat(sometimes.Where(part => State(part) == TriState.Unknown))) parameters[$"unread_{part}"] = "yes";
        parameters["missing"] = Names(missing);
        parameters["missingOne"] = missing.Count == 1 ? "yes" : "";
        parameters["optional"] = Names(optional);
        parameters["unread"] = Names(unread);

        var off = missing.Concat(optional).ToHashSet(StringComparer.Ordinal);
        // Memory integrity and VBS are switched on in Windows, but only run with virtualization on in the BIOS.
        var virtualizationOn = p.Extras?.Virtualization?.Enabled == true;
        var inWindows = off.Overlaps(["hvci", "vbs"]);
        parameters["virtualizationStep"] = inWindows && !virtualizationOn ? "yes" : "";
        parameters["windowsOnly"] = inWindows && virtualizationOn && unread.Count == 0 && off.IsSubsetOf(["hvci", "vbs"]) ? "yes" : "";
        parameters["biosStep"] = unread.Count > 0 || off.Count > 0 && parameters["windowsOnly"].Length == 0 ? "yes" : "";

        static string Names(HashSet<string> parts) =>
            Docs.Labels.List(Parts.Where(parts.Contains).Select(part => "@access" + char.ToUpperInvariant(part[0]) + part[1..]));
    }

    private static void Add(Dictionary<string, List<string>> map, string part, string name)
    {
        if (!map.TryGetValue(part, out var list)) map[part] = list = [];
        if (!list.Contains(name)) list.Add(name);
    }
}
