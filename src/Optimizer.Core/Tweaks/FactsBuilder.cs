using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// Builds the fact set for tweak conditions from the hardware profile, the findings and a few registry values
/// (user values come from the session user's hive). Facts that cannot be determined are left out (= unknown).
/// </summary>
public static class FactsBuilder
{
    /// <param name="ignored">
    /// The results the user ignores (<see cref="IgnoredResults.Key"/>): they are not in the facts, so nothing is
    /// recommended for them, in the window or by --apply-recommended.
    /// </param>
    public static Facts Build(HardwareProfile p, IReadOnlyList<Finding> findings, CatalogData catalog, IRegistryRoots? registry,
        IReadOnlyCollection<string>? ignored = null)
    {
        findings = IgnoredResults.Without(findings, ignored ?? []);
        var f = new Facts();
        f.Set("os.build", p.Os.Build);
        f.Set("os.revision", p.Os.Ubr > 0 ? p.Os.Ubr : null);
        f.Set("os.insider", p.Os.FlightingActive);
        f.Set("os.edition", p.Os.Edition.Length > 0 ? p.Os.Edition : null);
        f.Set("elevated", p.Elevation?.IsElevated);
        f.Set("device.managed", p.Managed?.IsManaged);
        f.Set("system.laptop", p.System is null ? null : p.IsLaptop);

        if (p.Cpu is { } cpu)
        {
            f.Set("cpu.vendor", cpu.Vendor.ToString().ToLowerInvariant());
            f.Set("cpu.x3dMultiCcd", X3d.Classify(cpu, catalog) == X3dLayout.MultiCcdAsymmetric);
        }

        if (p.Gpus is { } gpus)
        {
            var discrete = gpus.Where(g => g.Kind == GpuKind.Discrete).ToList();
            f.Set("gpu.hasDiscrete", discrete.Count > 0);
            // Right after an install a graphics card often still runs on Microsoft's basic driver: "no discrete card" then
            // says nothing about what the PC is for.
            f.Set("gpu.basicDriver", gpus.Any(g => g.Kind == GpuKind.Basic));
            f.Set("gpu.hasNvidia", gpus.Any(g => g.Vendor == Vendor.Nvidia && g.Kind == GpuKind.Discrete));
            f.Set("gpu.hasAmd", gpus.Any(g => g.Vendor == Vendor.Amd && g.Kind == GpuKind.Discrete));
            // appliesTo.gpuVendor "intel" reads this fact (Intel Arc); before, the name had no fact and never matched.
            f.Set("gpu.hasIntel", gpus.Any(g => g.Vendor == Vendor.Intel && g.Kind == GpuKind.Discrete));
            // HAGS needs WDDM 2.7+ and a supporting GPU/driver; every current discrete GPU qualifies but Intel's Arc A-Series
            // (intel.com, support article 000056788).
            f.Set("gpu.supportsHags", discrete.Any(g => !RegexCache.Get(@"Arc(\(TM\))?\s+(Pro\s+)?A\d{2,3}").IsMatch(g.Name)));
            // DLSS Frame Generation (RTX 40/50) requires HAGS.
            f.Set("gpu.supportsFrameGeneration", discrete.Any(g => RegexCache.Get(@"RTX\s*(40|50)\d{2}").IsMatch(g.Name)));
        }

        // VbsStatus is -1 when Win32_DeviceGuard could not be read: both facts stay unknown then.
        if (p.Firmware is { VbsStatus: >= 0 } fw)
        {
            f.Set("cpu.mbec", fw.MbecAvailable);
            f.Set("vbs.running", fw.VbsRunning);
        }
        if (p.Memory is { } mem) f.Set("memory.totalGb", Math.Round(mem.TotalBytes / (double)(1L << 30)));
        if (p.Power is { } pw)
        {
            f.Set("power.modernStandby", pw.ModernStandby);
            f.Set("power.personality", pw.Personality.ToString().ToLowerInvariant());
        }
        if (p.Storage is { } st)
        {
            f.Set("storage.ssdOnly", st.Disks.Count > 0 && st.Disks.All(d => d.MediaType == DiskMedia.Ssd || d.BusType == DiskBus.Usb));
        }
        if (p.Software is { } sw)
        {
            var strict = sw.AntiCheats.Where(a => catalog.AntiCheat.AntiCheats.FirstOrDefault(s => s.Id == a.Id)?.BlocksVbsOff == true).ToList();
            f.Set("anticheat.strict", strict.Count > 0);
            f.Set("anticheat.strictNames", string.Join(", ", strict.Select(a => a.DisplayName)));
            f.Set("anticheat.any", sw.AntiCheats.Count > 0);
            f.Set("software.games", sw.Launchers.Count > 0 || sw.GameLibraryPaths.Count > 0 || sw.Games.Count > 0);
        }
        f.Set("edge.microsoftProfile", p.Extras?.EdgeMicrosoftProfile);

        foreach (var group in findings.GroupBy(x => x.Id))
        {
            f.Set($"finding.{group.Key}.problem", group.Any(x => x.Status == FindingStatus.Problem));
            f.Set($"finding.{group.Key}.status", group.First().Status.ToString().ToLowerInvariant());
        }

        if (registry is not null) AddRegistryFacts(f, registry, p.Os.Edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase));
        return f;
    }

    /// <param name="home">A Home edition ("Core", "CoreN" and so on), which the recording policy does not cover.</param>
    private static void AddRegistryFacts(Facts f, IRegistryRoots r, bool home)
    {
        try
        {
            var dx = RegistryValue.Read(r, Hive.User, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings");
            var tokens = RegistryTokenAction.Parse(dx.Data);
            f.Set("display.autoHdr", tokens.TryGetValue("AutoHDREnable", out var hdr) && hdr == "1");

            var hist = RegistryValue.Read(r, Hive.User, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled");
            // The policy stops recording and leaves the user's switch on. Microsoft lists it for Pro and higher only.
            var policy = RegistryValue.Read(r, Hive.Machine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR");
            f.Set("gamedvr.backgroundRecording", hist is { Existed: true, Data: "1" } && (home || policy is not { Existed: true, Data: "0" }));
        }
        catch (Exception)
        {
            // User hive unavailable (no interactive session): the facts stay unknown.
        }

        var paging = RegistryValue.Read(r, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "PagingFiles");
        var (_, disabled, maxMb) = PageFile.Parse(paging.Existed ? paging.Data : null);
        f.Set("pagefile.disabled", disabled);
        f.Set("pagefile.maxMb", maxMb);

        // The User Choice Protection Driver loads at boot unless its service is disabled (Start 4). While it runs, Windows
        // denies writing values it protects, such as the Widgets policy, also to administrators (VM test on 26H2 Home).
        var ucpd = RegistryValue.Read(r, Hive.Machine, @"SYSTEM\CurrentControlSet\Services\UCPD", "Start");
        f.Set("ucpd.running", ucpd.Existed && ucpd.Data != "4");

        // Programs whose policies the catalog offers: installed for all users or for the session user (App Paths).
        f.Set("browser.chrome", ProgramInstalled(r, "chrome.exe"));
        f.Set("browser.brave", ProgramInstalled(r, "brave.exe"));
        f.Set("browser.firefox", ProgramInstalled(r, "firefox.exe"));
        f.Set("office.installed", OfficePrograms.Any(exe => ProgramInstalled(r, exe)));
    }

    /// <summary>The desktop apps of Microsoft 365 and Office; one of them is enough (a single app can be bought).</summary>
    private static readonly string[] OfficePrograms = ["winword.exe", "excel.exe", "powerpnt.exe", "outlook.exe"];

    private static bool ProgramInstalled(IRegistryRoots r, string exe)
    {
        var path = $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exe}";
        using (var machine = r.Open(Hive.Machine, path, writable: false)) if (machine is not null) return true;
        try
        {
            using var user = r.Open(Hive.User, path, writable: false);
            return user is not null;
        }
        catch (Exception)
        {
            return false; // no user hive: only the machine-wide install counts
        }
    }
}

/// <summary>
/// Parses Memory Management\PagingFiles (REG_MULTI_SZ). "?:\pagefile.sys" = managed on all drives; "C:\pagefile.sys 0 0" =
/// system-managed size on C:; "C:\pagefile.sys 1024 4096" = fixed initial/maximum size in MB; empty = no page file.
/// </summary>
public static class PageFile
{
    public static (bool? Managed, bool? Disabled, double? MaxMb) Parse(string? multiSz)
    {
        if (multiSz is null) return (null, null, null);
        var entries = multiSz.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (entries.Length == 0) return (false, true, null);
        var managed = false;
        double? max = null;
        foreach (var e in entries)
        {
            var parts = e.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts[0].StartsWith("?:", StringComparison.Ordinal)) managed = true;
            else if (parts.Length >= 3 && double.TryParse(parts[2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var m))
            {
                if (m == 0) managed = true; // "0 0" = system-managed size on that drive
                else max = (max ?? 0) + m;
            }
            else if (parts.Length == 1) managed = true; // no sizes given: system-managed
        }
        return (managed, false, managed ? null : max);
    }
}
