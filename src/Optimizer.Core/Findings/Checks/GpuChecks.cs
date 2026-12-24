using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.Findings.Checks;

/// <summary>
/// F5: GPU on Microsoft Basic Display Adapter (no vendor driver). Impact 5 when the adapter is the graphics card or the
/// only GPU; an extra adapter without a display next to a vendor-driven graphics card (usually the unused iGPU) is
/// information with impact 1 (variant "secondary").
/// </summary>
public sealed class BasicDisplayAdapterCheck : IFindingCheck
{
    public const string Id = "F5.basicDisplay";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Gpus is null)
        {
            yield return new Finding { Id = Id, Kind = FindingKind.Finding, Status = FindingStatus.Unknown, Impact = 5, Effects = [Effect.Fps] };
            yield break;
        }
        var basic = p.Gpus.Where(g => g.Kind == GpuKind.Basic).ToList();
        var secondary = basic.Count > 0 && basic.All(b => IsSecondary(b, p));
        yield return new Finding
        {
            Id = Id,
            Kind = FindingKind.Finding,
            Status = basic.Count == 0 ? FindingStatus.Ok : secondary ? FindingStatus.Info : FindingStatus.Problem,
            Variant = secondary ? "secondary" : null,
            Impact = secondary ? 1 : 5,
            Effects = [Effect.Fps, Effect.Stability],
            Facts = p.Gpus.Where(g => g.Kind != GpuKind.Virtual)
                .Select(g => new Fact("fact.gpuDriver", $"{g.Name}: {g.DriverProvider ?? "?"} {g.DriverVersion}")).ToList(),
        };
    }

    /// <summary>
    /// A basic-driver adapter that is not the graphics card: a vendor-driven discrete GPU exists, the basic one is not an
    /// NVIDIA device (NVIDIA makes no integrated GPUs for Windows PCs) and no display is connected to it.
    /// Without display data it cannot be told apart, so it counts as the main GPU.
    /// </summary>
    private static bool IsSecondary(GpuInfo basic, HardwareProfile p) =>
        basic.Vendor != Vendor.Nvidia &&
        p.Gpus!.Any(g => g.Kind == GpuKind.Discrete) &&
        p.Displays is { } displays &&
        !displays.Any(d => string.Equals(d.AdapterName, basic.Name, StringComparison.Ordinal));
}

/// <summary>
/// F15 (GPU part): driver older than ~6 months. Graphics whose vendor no longer releases drivers (NVIDIA Kepler, AMD
/// GCN 1 to 3, catalog <see cref="GpuCatalog.LegacyPatterns"/>) cannot get a newer one: information, variant "legacy".
/// </summary>
public sealed class GpuDriverAgeCheck : IFindingCheck
{
    public const string Id = "F15.gpuDriverAge";
    public const int MaxAgeDays = 183;
    public IReadOnlyList<string> DocIds => [Id];

    private readonly Func<DateTime> _today;

    /// <summary>Where each maker offers its graphics drivers.</summary>
    internal static readonly IReadOnlyDictionary<Vendor, string> DriverPages = new Dictionary<Vendor, string>
    {
        [Vendor.Nvidia] = "https://www.nvidia.com/en-us/drivers/",
        [Vendor.Amd] = "https://www.amd.com/en/support/download/drivers.html",
        [Vendor.Intel] = "https://www.intel.com/content/www/us/en/support/detect.html",
    };

    /// <param name="today">Clock for tests; default: the local date.</param>
    public GpuDriverAgeCheck(Func<DateTime>? today = null) => _today = today ?? (() => DateTime.Today);

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Gpus is null) yield break;
        foreach (var g in p.Gpus.Where(g => g.Kind is GpuKind.Discrete or GpuKind.Integrated && !IsUnusedIgpu(g, p)))
        {
            var age = g.DriverDate is { } d ? (int)(_today() - d.Date).TotalDays : (int?)null;
            var legacy = IsLegacy(g, c);
            var version = g.NvidiaDriverVersion is { } nv ? $"{nv} ({g.DriverVersion})" : g.DriverVersion ?? "?";
            yield return new Finding
            {
                Id = Id,
                InstanceKey = g.PnpDeviceId,
                Subject = g.Name,
                Kind = FindingKind.Finding,
                Status = age is null ? FindingStatus.Unknown : age <= MaxAgeDays ? FindingStatus.Ok : legacy ? FindingStatus.Info : FindingStatus.Problem,
                Variant = legacy ? "legacy" : null,
                Impact = 2,
                Effects = [Effect.Fps, Effect.Stability],
                Facts =
                [
                    new("fact.gpu", g.Name),
                    new("fact.driverVersion", version),
                    new("fact.driverDate", g.DriverDate?.ToString("yyyy-MM-dd") ?? "@unknown"),
                    new("fact.driverAgeDays", age?.ToString() ?? "@unknown"),
                ],
                Params = new Dictionary<string, string>
                {
                    ["gpu"] = g.Name,
                    ["vendorUrl"] = DriverPages.GetValueOrDefault(g.Vendor, ""),
                },
            };
        }
    }

    /// <summary>An iGPU without a display next to the graphics card of a desktop does not affect games: no driver advice for it.</summary>
    internal static bool IsUnusedIgpu(GpuInfo g, HardwareProfile p) =>
        g.Kind == GpuKind.Integrated && !p.IsLaptop && p.Gpus?.Any(x => x.Kind == GpuKind.Discrete) == true && p.Displays is { } displays &&
        !displays.Any(d => string.Equals(d.AdapterName, g.Name, StringComparison.Ordinal));

    public static bool IsLegacy(GpuInfo g, CatalogData c)
    {
        var key = g.Vendor.CatalogKey();
        return key is not null && c.Gpu.LegacyPatterns.TryGetValue(key, out var pattern) && RegexCache.Get(pattern).IsMatch(g.Name.Trim());
    }
}

/// <summary>
/// Advisor: Resizable BAR. Unsupported GPU family -> "Unsupported", never BIOS advice. Laptops get no BIOS
/// advice either: an inactive BAR is information there (variant "laptop"), only the laptop maker can add support.
/// </summary>
public sealed partial class RebarCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.rebar";

    /// <summary>
    /// Processors whose platform supports Resizable BAR: Intel Core 10th generation and newer (NVIDIA's list), AMD Ryzen
    /// 3000 and newer (AMD's Smart Access Memory claims), that is Zen 2 (family 17h from model 30h) and later families.
    /// Ryzen 1000 and 2000 and the Zen+ APUs 3200G and 3400G (family 17h below model 30h) are older. Null: not known.
    /// </summary>
    public static bool? PlatformSupportsRebar(CpuInfo? cpu)
    {
        if (cpu is null) return null;
        if (cpu.Vendor == Vendor.Amd) return cpu.Family switch { < 0x17 => false, 0x17 => cpu.Model >= 0x30, _ => true };
        if (cpu.Vendor != Vendor.Intel) return null;
        if (cpu.Name.Contains("Core(TM) Ultra", StringComparison.OrdinalIgnoreCase) || cpu.Name.Contains("Core Ultra", StringComparison.OrdinalIgnoreCase)) return true;
        var m = RegexCache.Get(@"\bi[3579]-(\d{4,5})").Match(cpu.Name);
        if (!m.Success) return null;
        var number = m.Groups[1].Value;
        // Five digits: the first two are the generation (i7-10700K, i5-13600K). Four digits starting with 1 are the
        // mobile chips of 10th to 14th gen (i7-1065G7, i7-1165G7, i5-1235U); other four digits are 2nd to 9th gen.
        var generation = number.Length == 5 || number[0] == '1' ? int.Parse(number[..2]) : int.Parse(number[..1]);
        return generation >= 10;
    }

    /// <summary>A BAR above 256 MB means the large BAR is active (classic BAR1 is 256 MB).</summary>
    public const long ClassicBarBytes = 256L * 1024 * 1024;

    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Gpus is null) yield break;
        foreach (var g in p.Gpus.Where(g => g.Kind == GpuKind.Discrete))
        {
            var rule = GpuProbe.RebarSupport(g, c);
            var active = g.LargestBarBytes is { } bar ? bar > ClassicBarBytes : (bool?)null;
            FindingStatus status;
            string variant;
            if (rule is null) { status = FindingStatus.Unknown; variant = "unknownGpu"; }
            else if (!rule.Supported) { status = FindingStatus.Unsupported; variant = "unsupported"; }
            else if (active is null) { status = FindingStatus.Unknown; variant = "unknownState"; }
            else if (active.Value) { status = FindingStatus.Ok; variant = "active"; }
            else if (p.IsLaptop) { status = FindingStatus.Info; variant = "laptop"; }
            // Only a platform that supports it can turn it on: older or unknown processors get no BIOS steps.
            else if (PlatformSupportsRebar(p.Cpu) != true) { status = FindingStatus.Info; variant = "platform"; }
            else { status = FindingStatus.Problem; variant = "off"; }

            var vendor = c.Bios.NormalizeVendor(p.Firmware?.BoardManufacturer);
            var menu = c.Bios.Find(vendor, BiosPlatform(p.Cpu), "rebar", p.Firmware?.BoardProduct);
            yield return new Finding
            {
                Id = Id,
                InstanceKey = g.PnpDeviceId,
                Subject = g.Name,
                Kind = FindingKind.Advisor,
                Status = status,
                Variant = variant,
                // Measured per vendor: Intel Arc (Intel: "must be enabled") about 23 % slower without it at 1080p, AMD up
                // to 17 % in recent games and 3 % on average, NVIDIA 0 to 2 % on average (TechPowerUp, Club386, TechSpot).
                Impact = rule?.Critical == true ? 4 : g.Vendor == Vendor.Nvidia ? 1 : 2,
                Effects = [Effect.Fps, Effect.Lows],
                Facts =
                [
                    new("fact.gpu", g.Name),
                    new("fact.rebarSupported", rule is null ? "@unknown" : rule.Supported ? "@yes" : "@no"),
                    new("fact.largestBar", g.LargestBarBytes is { } b ? FormatBytes(b) : "@unknown"),
                    new("fact.vram", g.VramBytes is { } v ? FormatBytes(v) : "@unknown"),
                    new("fact.uefi", p.Firmware?.IsUefi == true ? "@yes" : p.Firmware is null ? "@unknown" : "@no"),
                    new("fact.systemDiskStyle", FactValues.PartitionStyle(p.Firmware?.SystemDiskPartitionStyle)),
                ],
                Params = new Dictionary<string, string>
                {
                    ["gpu"] = g.Name,
                    ["board"] = p.Firmware?.Board ?? "",
                    ["menuPath"] = menu?.Path ?? "",
                    ["menuUnverified"] = menu is { Verified: false } ? "yes" : "",
                    ["cardUpdate"] = NeedsCardUpdate().IsMatch(g.Name) ? "yes" : "",
                    ["mbr"] = p.Firmware?.SystemDiskPartitionStyle == PartitionStyle.Mbr ? "yes" : "",
                    ["laptop"] = p.IsLaptop ? "yes" : "",
                },
            };
        }
    }

    /// <summary>The four desktop cards that NVIDIA says may need new firmware first (A.rebar, source 1).</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"RTX 30(?:60 Ti|[789]0)\b(?! Ti| Laptop)")]
    private static partial System.Text.RegularExpressions.Regex NeedsCardUpdate();

    /// <summary>Platform key for bios.json rebar entries: "intel", "amd" or "*" (Find falls back to "*").</summary>
    public static string BiosPlatform(CpuInfo? cpu) => cpu?.Vendor switch
    {
        Vendor.Intel => "intel",
        Vendor.Amd => "amd",
        _ => "*",
    };

    public static string FormatBytes(long bytes) => Platform.ByteSize.Format(bytes);
}

/// <summary>
/// Advisor: PCIe link of the graphics card, judged by what it can carry: lanes times generation. The generation drops at
/// idle, so the lower of what card and slot support counts, not the current one; the throttle check measures it under load.
/// A card with fewer lanes than it has room for costs about 1 % when what is left still carries as much as PCIe 4.0 x16
/// (variant "fullBandwidth", passed), a few percent down to half of that (a note), and clearly more below (a problem).
/// </summary>
public sealed class PcieLinkCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.pcieLink";
    public IReadOnlyList<string> DocIds => [Id];

    public enum LinkVerdict { Ok, SlotLimited, TrainedDown, Unknown }

    public static LinkVerdict Judge(PcieLink? card, PcieLink? platform)
    {
        if (card?.MaxWidth is not { } cardMax || card.CurrentWidth is not { } current || current == 0) return LinkVerdict.Unknown;
        if (current >= cardMax) return LinkVerdict.Ok;
        if (platform?.MaxWidth is { } slotMax && slotMax < cardMax && current >= slotMax) return LinkVerdict.SlotLimited;
        return LinkVerdict.TrainedDown;
    }

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Gpus is null) yield break;
        foreach (var g in p.Gpus.Where(g => g.Kind == GpuKind.Discrete))
        {
            var (card, slot) = (g.CardLink, g.PlatformPortLink);
            var verdict = Judge(card, slot);
            // The lower of the two; with only one known the link can be slower, never faster.
            var gen = Lower(card?.MaxGen, slot?.MaxGen);
            var bandwidth = PcieLink.Bandwidth(gen, card?.CurrentWidth);
            // What the last throttle check saw while the card worked. Not on laptops, whose maker's quiet mode may lower it.
            var measured = p.IsLaptop ? null : UnderLoad(g, p.Extras?.GraphicsThrottle);
            var measuredBandwidth = PcieLink.Bandwidth(measured?.Gen, measured?.Width ?? card?.CurrentWidth);
            // Many boards do not report the slot. A link that ran that fast, now or under load, proves it all the same.
            var full = card?.MaxGen is not null && slot?.MaxGen is not null && bandwidth >= c.Gpu.PcieLink.Full
                || PcieLink.Bandwidth(card?.CurrentGen, card?.CurrentWidth) >= c.Gpu.PcieLink.Full || measuredBandwidth >= c.Gpu.PcieLink.Full;
            var fewerLanes = verdict is LinkVerdict.SlotLimited or LinkVerdict.TrainedDown;
            // Laptop graphics are often wired with fewer lanes by design: information, never "move the card".
            var designLimited = p.IsLaptop && fewerLanes;

            var status = verdict == LinkVerdict.Unknown ? FindingStatus.Unknown
                : !fewerLanes ? FindingStatus.Ok
                : designLimited ? FindingStatus.Info
                : bandwidth <= c.Gpu.PcieLink.Low ? FindingStatus.Problem
                : full ? FindingStatus.Ok
                : FindingStatus.Info;
            var variant = !fewerLanes ? null : designLimited ? "designLimited" : status == FindingStatus.Ok ? "fullBandwidth" : verdict == LinkVerdict.SlotLimited ? "slotLimited" : "trainedDown";

            // Slower than card and slot allow is a riser, a dirty slot or a BIOS setting.
            // Only with the slot's own maximum known: otherwise the slot may simply not offer more.
            if (status != FindingStatus.Problem && measured is not null && slot?.MaxGen is not null && measured.Gen < Lower(gen, measured.MaxGen) && measuredBandwidth < c.Gpu.PcieLink.Full)
                (status, variant) = (measuredBandwidth <= c.Gpu.PcieLink.Low ? FindingStatus.Problem : FindingStatus.Info, "underLoad");

            yield return new Finding
            {
                Id = Id,
                InstanceKey = g.PnpDeviceId,
                Subject = g.Name,
                Kind = FindingKind.Advisor,
                Status = status,
                Variant = variant,
                Impact = variant == "fullBandwidth" ? 0 : status == FindingStatus.Problem ? 3 : 2,
                Effects = [Effect.Fps, Effect.Lows],
                Facts =
                [
                    new("fact.gpu", g.Name),
                    new("fact.cardMaxLink", PcieLink.Format(g.CardLink?.MaxGen, g.CardLink?.MaxWidth)),
                    new("fact.currentLink", PcieLink.Format(g.CardLink?.CurrentGen, g.CardLink?.CurrentWidth)),
                    new("fact.slotMaxLink", PcieLink.Format(g.PlatformPortLink?.MaxGen, g.PlatformPortLink?.MaxWidth)),
                    .. measured is null ? (Fact[])[] : [new("fact.linkUnderLoad",
                        $"{PcieLink.Format(measured.Gen, measured.Width)} ({p.Extras!.GraphicsThrottle!.Measured.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)})")],
                    new("fact.onCardSwitchHops", g.SwitchHopsSkipped.ToString()),
                ],
                Params = new Dictionary<string, string>
                {
                    ["gpu"] = g.Name,
                    ["lanes"] = card?.CurrentWidth?.ToString() ?? "",
                    ["gen"] = gen?.ToString() ?? "",
                    ["loadGen"] = measured?.Gen.ToString() ?? "",
                },
            };
        }
    }

    private static int? Lower(int? a, int? b) => a is { } x && b is { } y ? Math.Min(x, y) : a ?? b;

    /// <summary>The card's link in the last throttle check; null when that is too old to say anything or saw no load on this card.</summary>
    private static Tools.GpuLinkUnderLoad? UnderLoad(GpuInfo g, Tools.ThrottleResult? last) =>
        last is null || DateTimeOffset.Now - last.Measured > ThrottleCheck.MaxAge ? null
        : last.GpuLinks?.FirstOrDefault(l => string.Equals(l.Gpu, g.Name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// A.videoMemory: a graphics card with 8 GB of video memory or less. A game that needs more moves the rest over the PCIe
/// link into the PC's memory. On a link with few lanes (variant "slowLink") or with little memory (variant "memory") that
/// ends in stutter, so it is worth keeping the textures below the limit. Never a problem: it only concerns games that need
/// more, and the first step is a game setting.
/// </summary>
public sealed class VideoMemoryCheck : IPhysicalHardwareCheck
{
    public const string Id = "A.videoMemory";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        var rule = c.Gpu.VideoMemory;
        // Windows reports a little less than the size on the box.
        static bool AtMost(long bytes, double gb) => bytes <= (gb + 0.5) * (1L << 30);
        foreach (var g in p.Gpus?.Where(g => g.Kind == GpuKind.Discrete) ?? [])
        {
            var small = g.VramBytes is { } vram ? AtMost(vram, rule.LimitGb) : (bool?)null;
            var (card, slot) = (g.CardLink, g.PlatformPortLink);
            // Lanes as they run; the generation as card and slot allow, because the current one drops at idle.
            var lanes = card?.CurrentWidth is > 0 ? card.CurrentWidth : card?.MaxWidth;
            var gen = card?.MaxGen is { } cardGen && slot?.MaxGen is { } slotGen ? Math.Min(cardGen, slotGen) : (int?)null;
            var slowLink = lanes is null ? null : lanes > rule.MaxLanes ? false
                // One of the two alone can show that the link is slow, not that it is fast.
                : (card?.MaxGen ?? int.MaxValue) <= rule.MaxGen || (slot?.MaxGen ?? int.MaxValue) <= rule.MaxGen ? true
                // Many boards do not report the slot, but a link that runs that fast right now shows it.
                : gen is null && !(card?.CurrentGen > rule.MaxGen) ? null : (bool?)false;
            var littleMemory = p.Memory is { } memory ? AtMost(memory.TotalBytes, rule.SystemMemoryGb) : (bool?)null;

            var (status, variant) = small switch
            {
                null => (FindingStatus.Unknown, null),
                false => (FindingStatus.Ok, "enough"),
                _ when slowLink == true => (FindingStatus.Info, "slowLink"),
                _ when littleMemory == true => (FindingStatus.Info, "memory"),
                _ when slowLink is null || littleMemory is null => (FindingStatus.Unknown, null),
                _ => (FindingStatus.Ok, (string?)null),
            };
            var size = g.VramBytes is { } v ? RebarCheck.FormatBytes(v) : "";
            yield return new Finding
            {
                Id = Id,
                InstanceKey = g.PnpDeviceId,
                Subject = g.Name,
                Kind = FindingKind.Advisor,
                Status = status,
                Variant = variant,
                Impact = variant == "slowLink" ? 3 : 2,
                Effects = [Effect.Lows, Effect.Stutter],
                Facts =
                [
                    new("fact.gpu", g.Name),
                    new("fact.vram", size.Length > 0 ? size : "@unknown"),
                    new("fact.cardMaxLink", PcieLink.Format(card?.MaxGen, card?.MaxWidth)),
                    new("fact.slotMaxLink", PcieLink.Format(slot?.MaxGen, slot?.MaxWidth)),
                    new("fact.ramTotal", p.Memory is { } m ? RebarCheck.FormatBytes(m.TotalBytes) : "@unknown"),
                ],
                Params = new Dictionary<string, string>
                {
                    ["gpu"] = g.Name,
                    ["vram"] = size,
                    ["lanes"] = lanes?.ToString() ?? "",
                    ["gen"] = gen?.ToString() ?? "",
                    ["memory"] = p.Memory is { } total ? RebarCheck.FormatBytes(total.TotalBytes) : "",
                    ["littleMemory"] = littleMemory == true ? "yes" : "",
                    // A slot of an older generation than the card's holds it back: a board question, on a desktop only.
                    ["olderSlot"] = !p.IsLaptop && slot?.MaxGen < card?.MaxGen ? "yes" : "",
                    ["laptop"] = p.IsLaptop ? "yes" : "",
                },
            };
        }
    }
}
