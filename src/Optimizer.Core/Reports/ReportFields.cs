using System.Text.RegularExpressions;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Reports;

/// <summary>What a report does with a value.</summary>
internal enum FieldRule
{
    /// <summary>Never shown: it is about the user (a network, a folder, a device by its name), or nobody decided yet.</summary>
    Hidden,

    /// <summary>A number, a date, a state or the name of a part: shown, after <see cref="ReportCleaner"/>.</summary>
    Shown,

    /// <summary>As <see cref="Shown"/>; four numbers with dots in it are a version and no network address.</summary>
    Version,

    /// <summary>A folder or a drive with its name: only the drive letter.</summary>
    Drive,

    /// <summary>Programs or games on this PC: only when the user ticks "names of programs and games".</summary>
    Program,

    /// <summary>A web address of the catalog; anything else in it is dropped.</summary>
    Link,
}

/// <summary>
/// The allowlist: which facts and page values of a result may leave the PC, by name. What is not listed stays out, so a new
/// check adds nothing to a report by itself; a test asks for a decision for every "fact.*" label and every {{value}} of the
/// pages.
/// </summary>
internal static class ReportFields
{
    private static Dictionary<string, FieldRule> Table(params (FieldRule Rule, string Names)[] rows) =>
        rows.SelectMany(r => r.Names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(n => (n, r.Rule))).ToDictionary(x => x.n, x => x.Rule, StringComparer.Ordinal);

    /// <summary>Facts by their label without "fact.".</summary>
    internal static readonly IReadOnlyDictionary<string, FieldRule> Facts = Table(
        (FieldRule.Shown, """
            display resolution currentRefresh maxOfferedRefresh maxOfferedAnyResolution connectedTo edidMaxRefresh edidMinRefresh nativeResolution nativeOffered
            nativeListed colorFormat discreteGpu displayAdapter gpu integratedGpu gpusDetected internalPanel externalOnDgpu connection vrrPossible gsyncEnabled
            gsyncMode dlssModel driverDate driverAgeDays listDate rebarSupported largestBar vram uefi systemDiskStyle cardMaxLink currentLink
            slotMaxLink linkUnderLoad onCardSwitchHops ssdMaxLink cpu microcodeBios microcodeCurrent microcodeRequired l3Domains maxProcessorState boostMode
            powerPersonality powerMode energySaver acPower coreParkingMinCores ramModule ramRated ramConfigured ramModuleCount ramSlot ramTotal ramUsable
            ramSweetSpotLow ramSweetSpotHigh hypervisor virtualizationFirmware unexpectedCount lastUnexpected stopCode sinceOwnChanges fatalErrors correctedErrors
            pcieErrors fatalPcieErrors gpuResets lastGpuReset gpuDriverErrors lastGpuDriverError blackScreenReports driveDefects driveRetries driveResets
            lastDriveReset driverPolicyStage restartForUpdates restartForServicing freeSpace moreGames moreEntries disk smr trim secureBoot tpm tpmReady
            tpmManufacturer vbs hvci mbec iommu antiCheats leftoverValue lastCumulative lastUpdateSearch updatesPausedUntil exclusionsOther
            recoveryEnvironment systemProtection driveCopies newestDriveCopy startsWithWindows programConfirmed adapter adapterMaxSpeed linkSpeed speedDuplex
            wifiBand wifiBandsVisible biosDate biosAgeDays board kek2023 windowsUefiCa2023 microsoftUefiCa2023 optionRomCa2023 servicingStatus nvFrameRateLimit
            nvPowerMode nvVSync overlayRunning gameMode gameBar startupCount measuredAt samples cpuBusyShare cpuLimitedShare cpuLowestLimit cpuMaxTemp
            gpuMeasuredAt gpuThermalShare gpuPowerShare gpuSlowdownShare gpuMaxTemp gpuPowerLimit gpuPowerDraw batteryDrainedShare previousCheck diskHealth
            diskTemperature diskWear diskUncorrectedErrors diskPowerOnHours diskSpare diskMinutesWarm diskMinutesHot diskMediaErrors diskWritten batteryLevel
            batteryDesign batteryFull batteryHealth
            antiCheat.vanguard antiCheat.faceit antiCheat.javelin antiCheat.eac antiCheat.battleye
            protection.antivirus protection.firewall protection.uac protection.updates
            required.uefi required.secureBoot required.tpm2 required.hvci required.iommu required.vbs
            sometimes.uefi sometimes.secureBoot sometimes.tpm2 sometimes.hvci sometimes.iommu sometimes.vbs
            """),
        (FieldRule.Version, "gpuDriver gpuDriverInstalled driverVersion fixedVersion nvidiaDriver bios agesa chipsetPackage dttDriver diskFirmware pawnIo"),
        (FieldRule.Drive, "volume library recordingFolder fileSystemDamage"),
        (FieldRule.Program, "gameOnDisk gameWithoutPreference startupProgram backgroundProcess remoteProgram installedBefore driverBlocked driverVulnerable driverBlockedLater"),
        // The names of a power plan, a network and a connected device are the user's own words ("Anna's headphones"), and
        // the entries of the protection checks are folders, files and commands.
        (FieldRule.Hidden, """
            powerPlan wifiNetwork problemDevice usbDevice exclusionFolder exclusionExtension exclusionProcess unusualAutostart unusual.signIn unusual.insteadOfProgram
            unusual.everyProgram unusual.commandPrompt unusual.beforeWindows unusual.event unusual.component unusual.start
            """));

    /// <summary>The values of the pages. One that is not shown gets neutral words ("report.hidden.*"), so its sentence still reads.</summary>
    internal static readonly IReadOnlyDictionary<string, FieldRule> Params = Table(
        (FieldRule.Shown, """
            gpu dgpu disk display displays externalOnDgpu min max count configured rated cap capTarget capPerGame antiCheats overlays usable link installed
            adapter vram speed missing until optional unread native nativeOffered nativeListed low high drivers current cpu stopCode part offered menuPath listDate
            homeLimit health gsyncRefresh gen lanes loadGen memory total temperature minutesWarm minutesHot sinceDriver changesDay refresh profileName gpuLimit
            fourDimmMts edidMax device days biosDate biosKey board laptopApp tool driveTool flashTool faultSources
            short_en short_de faults_en faults_de steps_en steps_de biosSteps_en biosSteps_de meaning_en meaning_de
            menuIommu menuUpdate menuCsm menuSecureBoot menuTpm menuVirtualization
            """),
        (FieldRule.Version, "version firmware fixed target pawnIo"),
        (FieldRule.Drive, "volume library recordings"),
        (FieldRule.Program, "names games P.remoteTools:tool"),
        (FieldRule.Link, "supportUrl vendorUrl driverUrl toolUrl driveToolUrl download"),
        (FieldRule.Hidden, "ssid A.problemDevices:names A.usbSpeed:names"));

    /// <summary>Values that are whole sentences from Tunero's own catalog.</summary>
    internal static readonly IReadOnlySet<string> CatalogTexts = new HashSet<string>(StringComparer.Ordinal)
    {
        "short_en", "short_de", "faults_en", "faults_de", "steps_en", "steps_de", "biosSteps_en", "biosSteps_de", "meaning_en", "meaning_de", "faultSources",
    };

    /// <summary>The rule of a page value; one check can have its own for a name others use too ("P.remoteTools:tool").</summary>
    internal static FieldRule Param(string finding, string name) =>
        Params.TryGetValue($"{finding}:{name}", out var own) ? own : Params.GetValueOrDefault(name);

    internal static FieldRule Fact(string labelKey) =>
        labelKey.StartsWith("fact.", StringComparison.Ordinal) ? Facts.GetValueOrDefault(labelKey["fact.".Length..]) : FieldRule.Hidden;

    /// <summary>Results whose subject is a program or a game; the names of parts are recognized by the profile itself.</summary>
    internal static readonly IReadOnlySet<string> ProgramSubjects = new HashSet<string>(StringComparer.Ordinal) { "P.remoteTools", "F12.gamesOnHdd" };
}

/// <summary>What a report needs to turn one result into words that may leave the PC.</summary>
internal sealed partial class ReportGate
{
    private readonly ReportCleaner _cleaner;
    private readonly bool _programNames;

    /// <summary>Names of the parts the scan read: a result about one of them may say which.</summary>
    private readonly HashSet<string> _parts;

    /// <summary>A drive's name can be changed in Windows: the maker's own takes its place, or the word for a drive.</summary>
    private readonly List<(Regex Name, string Model)> _renamed;

    public ReportGate(HardwareProfile? profile, ReportCleaner cleaner, string lang, bool programNames)
    {
        _cleaner = cleaner;
        _programNames = programNames;
        Lang = lang;
        LeftOut = Labels.Current.Get(lang, "report.leftOut");
        var disks = profile?.Storage?.Disks ?? [];
        _renamed = [.. disks.Where(d => d.FriendlyName.Trim().Length > 0 && d.FriendlyName.Trim() != d.Model.Trim())
            .OrderByDescending(d => d.FriendlyName.Length)
            .Select(d => (new Regex(@"(?<![\p{L}\p{N}])" + Regex.Escape(d.FriendlyName.Trim()) + @"(?![\p{L}\p{N}])", RegexOptions.CultureInvariant),
                d.Model.Trim() is { Length: > 0 } model ? model : Labels.Current.Get(lang, "fact.disk")))];
        _parts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in (profile?.Displays ?? []).Select(d => d.FriendlyName)
                     .Concat((profile?.Gpus ?? []).SelectMany(g => new[] { g.Name, g.ShortName }))
                     .Concat(disks.Select(d => d.Model)).Concat(disks.Select(d => d.FriendlyName))
                     .Concat((profile?.Extras?.Nics ?? []).Select(n => n.Description))
                     .Append(profile?.Firmware?.Board))
            if (name?.Trim() is { Length: > 0 } part) _parts.Add(part);
    }

    public string Lang { get; }

    /// <summary>"(left out)" in the report's language.</summary>
    public string LeftOut { get; }

    /// <summary>The user allowed names of programs and games.</summary>
    public bool ProgramNames => _programNames;

    /// <summary>A name was replaced or a fact dropped since the last look.</summary>
    public bool TakeLeftOut()
    {
        var was = _somethingLeftOut;
        _somethingLeftOut = false;
        return was;
    }

    private bool _somethingLeftOut;

    /// <summary>A text of a listed field, in one line and with its own signs marked as such (<see cref="ReportMarkup.Literal"/>).</summary>
    public string Text(string? value, bool version = false) => ReportMarkup.Literal(Lines().Replace(Cleaned(value, version), " "));

    private string Cleaned(string? value, bool version = false)
    {
        var text = value?.Trim() ?? "";
        foreach (var (name, model) in _renamed) text = name.Replace(text, _ => model);
        return _cleaner.Clean(text, LeftOut, version);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Lines();

    /// <summary>
    /// The name of a part the scan read, also with the processor a change ties it to, or drives with their letters; null for any
    /// other name.
    /// </summary>
    public string? Part(string subject)
    {
        var name = Letters().Replace(subject.Split(Tweaks.DeviceTweaks.CpuSeparator)[0], "").Trim();
        return _parts.Contains(name) || name.Split(", ").All(_parts.Contains) ? Text(subject) : null;
    }

    /// <summary>" (C:, D:)" after a drive's name.</summary>
    [GeneratedRegex(@" \([A-Z]:(?:, [A-Z]:)*\)(?=, |$)", RegexOptions.CultureInvariant)]
    private static partial Regex Letters();

    /// <summary>A program's or game's name when the user allowed them, else null.</summary>
    public string? Program(string? name)
    {
        // Many names end with the program's version.
        if (_programNames) return Text(name, version: true);
        _somethingLeftOut = true;
        return null;
    }

    /// <summary>
    /// The result with only what may leave the PC, in the report's words: facts the list does not name are gone, page values
    /// are cleaned or replaced, and an unlisted one still counts as set where a page only asks whether it is.
    /// </summary>
    public Finding Of(Finding finding)
    {
        var facts = new List<Fact>();
        foreach (var fact in finding.Facts)
            if (!fact.Personal && Value(ReportFields.Fact(fact.LabelKey), Labels.Current.Value(Lang, fact.Value)) is { Length: > 0 } value) facts.Add(new Fact(fact.LabelKey, value));
            else _somethingLeftOut = true;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in finding.Params)
            values[name] = value.Length == 0 ? ""
                // Paragraphs of the catalog's own text, with its marks.
                : ReportFields.CatalogTexts.Contains(name) ? ReportMarkup.LiteralTags(Cleaned(value))
                : Value(ReportFields.Param(finding.Id, name), Labels.Current.Value(Lang, value)) ?? Neutral(name);
        return new Finding
        {
            Id = finding.Id, Kind = finding.Kind, Status = finding.Status, Impact = finding.Impact, Effects = finding.Effects, Critical = finding.Critical,
            Variant = finding.Variant, Subject = Subject(finding), Facts = facts, Params = values,
        };
    }

    private string? Value(FieldRule rule, string value) => rule switch
    {
        FieldRule.Shown => Text(value),
        FieldRule.Version => Text(value, version: true),
        FieldRule.Drive => Drives(value),
        FieldRule.Program when _programNames => Text(value, version: true),
        FieldRule.Link => Link(value),
        _ => null,
    };

    /// <summary>"D:" of a folder or of a drive with its name, each once; null when there is none.</summary>
    private static string? Drives(string value)
    {
        var letters = value.Split(',').Select(v => v.Trim()).Where(v => v.Length >= 2 && char.IsAsciiLetter(v[0]) && v[1] == ':').Select(v => $"{char.ToUpperInvariant(v[0])}:").Distinct().ToList();
        return letters.Count == 0 ? null : string.Join(", ", letters);
    }

    /// <summary>A web address as it is; one that holds a name (the board's, in its maker's address) only when that name is clean.</summary>
    private string? Link(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length > 0) return null;
        var plain = Uri.UnescapeDataString(uri.PathAndQuery + uri.Fragment);
        return Cleaned(plain) == plain.Trim() ? uri.AbsoluteUri : $"https://{uri.Host}/";
    }

    private string Neutral(string param)
    {
        _somethingLeftOut = true;
        var own = "report.hidden." + param;
        return Labels.Current.Has(Lang, own) ? Labels.Current.Get(Lang, own) : LeftOut;
    }

    private string? Subject(Finding finding)
    {
        if (finding.Subject is not { Length: > 0 } subject) return null;
        if (subject.StartsWith('@')) return Labels.Current.Value(Lang, subject);
        if (Part(subject) is { } part) return part;
        if (subject.Length <= 3 && Drives(subject) is { } drive) return drive;
        if (!ReportFields.ProgramSubjects.Contains(finding.Id)) return null;
        // About a folder: its drive helps, a title that ends with "(left out)" does not.
        if (Cleaned(subject) != LeftOut) return Program(subject);
        _somethingLeftOut = true;
        return Drives(subject);
    }
}
