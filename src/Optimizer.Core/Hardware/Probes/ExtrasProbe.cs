using System.Diagnostics;
using System.Net.NetworkInformation;
using Microsoft.Win32;
using Optimizer.Core.Catalog;
using Optimizer.Core.Interop;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// Collects <see cref="HardwareExtras"/>. Every part is isolated (a failure leaves that part empty or null) and the
/// parts run in parallel: one after another they took as long as the slowest ones added up (a 3 second process sample,
/// the event log, the installed programs).
/// </summary>
public static class ExtrasProbe
{
    /// <summary>How long background CPU use is sampled (F11).</summary>
    public static readonly TimeSpan SampleWindow = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Longest wait for one part. A part that hangs (a signature check of a file on a network share that does not answer,
    /// a stuck WLAN service or WMI query) leaves only its own result empty; the other parts and their checks still count.
    /// </summary>
    private static readonly TimeSpan PartTimeLimit = TimeSpan.FromSeconds(30);

    private const string NicClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";

    /// <summary>Starts every part and returns what puts together the ones that have answered by then.</summary>
    /// <param name="cpu">
    /// This and the other probes are the scan's own, still running: a part that needs one of them waits for it, the
    /// rest start at once.
    /// </param>
    /// <param name="previous">
    /// The previous result, after a change made by this app: parts that no tweak or fix can change (installed programs,
    /// drive health, shutdown history, the background process sample, AGESA, TPM, NVMe links) are taken from it
    /// instead of being read again, unless it could not read them.
    /// </param>
    /// <param name="stale">What changed since <paramref name="previous"/> and is read again all the same.</param>
    /// <param name="startupLater">The first result does not wait for the programs that start with Windows.</param>
    internal static Func<HardwareExtras> Start(ScanParts parts, CatalogData catalog, PartRead<CpuInfo> cpu, PartRead<IReadOnlyList<GpuInfo>> gpus, PartRead<FirmwareInfo> firmware,
        PartRead<IReadOnlyList<DisplayInfo>> displays, PartRead<ElevationInfo> elevation, PartRead<SoftwareInfo> software, HardwareProfile? previous, StaleParts stale, bool startupLater)
    {
        var reuse = previous?.Extras;
        PartRead<T> Part<T>(string part, Func<T?> f, params PartRead[] after) => parts.Read(part, PartTimeLimit, f, startupLater && ScanPart.OnlyNotes.Contains(part), after);
        // From the previous result, or read when there is none that has it.
        PartRead<T> Once<T>(string part, Func<HardwareExtras, T?> last, Func<T?> f, params PartRead[] after) =>
            reuse is not null && !previous!.ProbeFailed(part) ? PartRead<T>.Kept(part, last(reuse)) : Part(part, f, after);

        // The user's programs and startup entries need the account's SID, which the elevation probe gives at once.
        bool Elevated() => elevation.Value?.IsElevated == true;
        string? UserSid() => elevation.Value?.SessionUserSid ?? elevation.Value?.ProcessUserSid;

        var nics = Part(ScanPart.Nics, ReadNics);
        var agesa = Once<(Version Version, string Source)?>(ScanPart.Agesa, r => r.Agesa is { } v ? (v, r.AgesaSource ?? "") : null,
            () => cpu.Value?.Vendor == Vendor.Amd ? FindAgesa(FirmwareExtras.SmbiosStrings()) : null, cpu);
        // Read with the rest of the TPM in the firmware probe (one Win32_Tpm query per scan).
        var tpm = Part(ScanPart.Tpm, () => firmware.Value?.TpmManufacturer, firmware);
        var trim = Part(ScanPart.Trim, () => new TrimSetting(Reg.HklmInt(@"SYSTEM\CurrentControlSet\Control\FileSystem", "DisableDeleteNotification")));
        var secureBoot = Part(ScanPart.SecureBoot, () => !Elevated() || firmware.Value?.SecureBoot != TriState.Yes ? null
            : reuse is not null && !previous!.ProbeFailed(ScanPart.SecureBoot) ? reuse.SecureBootCerts : FirmwareExtras.ReadSecureBootCerts(), elevation, firmware);
        var overlay = Part(ScanPart.PowerMode, FirmwareExtras.EffectiveOverlay);
        var wifi = Part(ScanPart.Wifi, Wlan.Connections);
        var nvme = Once<IReadOnlyList<NvmeLink>>(ScanPart.NvmeLinks, r => r.NvmeLinks, ReadNvmeLinks);
        var overlays = Part(ScanPart.Overlays, () => RunningOverlays(catalog));
        var services = Part(ScanPart.Services, () => catalog.Extras.AllServiceNames
            .Where(s => Reg.HklmKeyExists($@"SYSTEM\CurrentControlSet\Services\{s}")).ToHashSet(StringComparer.OrdinalIgnoreCase));
        // The driver settings open at once; only the G-SYNC state per display waits for the display probe.
        var nvidia = Part(ScanPart.Nvidia, ReadNvidiaSettings);
        var nvidiaDisplays = Part(ScanPart.NvidiaDisplays, () => ReadNvidiaDisplays(displays.Value), displays);
        var nvidiaDlss = Part(ScanPart.NvidiaDlss, () => ReadDlssOverrides(software.Value), software);
        var programs = reuse is not null && !stale.HasFlag(StaleParts.Programs) && !previous!.ProbeFailed(ScanPart.Programs)
            ? PartRead<IReadOnlyList<InstalledProgram>>.Kept(ScanPart.Programs, reuse.Programs) : Part(ScanPart.Programs, () => InstalledPrograms.Read(UserSid()), elevation);
        var startup = Part(ScanPart.Startup, () => ReadStartupPrograms(UserSid()), elevation);
        var edge = Part(ScanPart.Edge, () => EdgeProfiles.HasMicrosoftAccount(UserSid()), elevation);
        var disks = Once(ScanPart.DiskHealth, r => r.DiskHealth, Tools.DiskHealthReader.Read);
        var virtualization = Part(ScanPart.Virtualization, StabilityProbe.ReadVirtualization);
        // The event logs: no change of this app adds a fault within seconds.
        var stability = Once(ScanPart.EventLogs, r => new Stability.StabilityRead(r.UnexpectedShutdowns, r.Stability),
            () => Stability.StabilityReader.Read(new Stability.WindowsEventLog(), Stability.SystemDevices.Create()));
        var devices = Part(ScanPart.Devices, ProblemDevices.Read);
        var usb = Part(ScanPart.Usb, UsbDevices.Read);
        var power = Once(ScanPart.PowerHistory, r => r.PowerHistory, () => PowerProbe.HasBattery() ? Stability.PowerHistory.Read(new Stability.WindowsEventLog()) : null);
        var throttle = Part(ScanPart.Throttle, () => Tools.HealthStore.Judged(Tools.HealthStore.LoadThrottles(Tools.HealthStore.DefaultFolder), Findings.Checks.ThrottleCheck.MaxAge));
        var msi = Part(ScanPart.Msi, () => ReadMsiDevices(gpus.Value, nics.Value ?? []), gpus, nics);
        var protection = ProtectionProbe.Start(catalog, UserSid, Elevated, reuse?.Protection, new PartRunner(parts, elevation, startupLater), stale);

        return () => new HardwareExtras
        {
            TpmManufacturer = tpm.Value,
            Agesa = agesa.Value?.Version,
            AgesaSource = agesa.Value?.Source,
            Trim = trim.Value,
            SecureBootCerts = secureBoot.Value,
            PowerOverlay = overlay.Value,
            Nics = nics.Value ?? [],
            MsiDevices = msi.Value ?? [],
            Wifi = wifi.Value ?? [],
            NvmeLinks = nvme.Value ?? [],
            RunningOverlays = overlays.Value ?? [],
            OverlaysUnread = overlays.Value is null,
            ServicesPresent = services.Value ?? new HashSet<string>(),
            Nvidia = CombineNvidia(nvidia.Value, nvidiaDisplays.Value, nvidiaDlss.Value),
            Programs = programs.Value ?? [],
            StartupPrograms = startup.Value,
            EdgeMicrosoftProfile = edge.Value,
            DiskHealth = disks.Value ?? [],
            DiskHealthUnread = disks.Value is null,
            Virtualization = virtualization.Value,
            UnexpectedShutdowns = stability.Value?.Shutdowns,
            Stability = stability.Value?.Data,
            OwnChanges = reuse?.OwnChanges,
            ProblemDevices = devices.Value,
            UsbDevices = usb.Value,
            PowerHistory = power.Value,
            // The 3 second sample runs after the scan (HardwareScanner); a rescan after a change keeps the last one.
            BackgroundCpu = reuse?.BackgroundCpu,
            LastThrottle = throttle.Value?.Last,
            PreviousThrottle = throttle.Value?.Previous,
            LastGameThrottle = throttle.Value?.Game,
            Protection = protection(),
        };
    }

    /// <summary>For <see cref="ProtectionProbe"/>, whose parts are parts of the scan like the others.</summary>
    private sealed class PartRunner(ScanParts parts, PartRead elevation, bool startupLater) : IPartRunner
    {
        public Func<T?> Run<T>(string part, Func<T?> read) where T : class
        {
            var started = parts.Read(part, PartTimeLimit, read, startupLater && ScanPart.OnlyNotes.Contains(part), elevation);
            return () => started.Value;
        }
    }

    /// <summary>First SMBIOS string that carries an AGESA version, with the string itself (the package name tells desktop from mobile).</summary>
    public static (Version Version, string Source)? FindAgesa(IEnumerable<string> smbiosStrings)
    {
        foreach (var s in smbiosStrings)
            if (FirmwareExtras.AgesaVersion([s]) is { } v) return (v, s);
        return null;
    }

    // ---------------- NICs ----------------

    /// <summary>NDIS *SpeedDuplex enumeration (Microsoft "Enumeration Keywords"): 0 auto; 1 to 10 fixed; values ≥ 1000 = Mbps.</summary>
    public static int? SpeedDuplexMbps(string value) => value switch
    {
        "1" or "2" => 10,
        "3" or "4" => 100,
        "5" or "6" => 1000,
        "7" => 10_000,
        "8" => 20_000,
        "9" => 40_000,
        "10" => 100_000,
        _ => int.TryParse(value, out var v) && v >= 1000 ? v : null,
    };

    private static List<NicDetail> ReadNics()
    {
        var classKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sub in Reg.HklmSubKeys(NicClass).Where(s => s.Length == 4 && s.All(char.IsAsciiDigit)))
            if (Reg.HklmString($@"{NicClass}\{sub}", "NetCfgInstanceId") is { } id) classKeys[id] = $@"{NicClass}\{sub}";

        var list = new List<NicDetail>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces()
                     .Where(n => n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet))
        {
            classKeys.TryGetValue(n.Id, out var classKey);
            // Adapters without a class key are skipped. Virtual miniports (Hyper-V vEthernet, WAN Miniport, Wintun) do have
            // one: checks that need a real card use NicDetail.IsPhysical.
            if (classKey is null) continue;
            var keywords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var allowed = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
            using (var key = Reg.OpenHklm(classKey))
            using (var ndi = Reg.OpenHklm($@"{classKey}\Ndi\params"))
            {
                if (key is null) continue;
                // A driver without advanced properties (no Ndi\params) still counts: the Wi-Fi band check must know that a
                // cable is connected. Only its keyword lists stay empty.
                foreach (var param in ndi?.GetSubKeyNames() ?? [])
                {
                    if (key.GetValue(param) is { } v) keywords[param] = v.ToString() ?? "";
                    using var en = ndi!.OpenSubKey($@"{param}\enum");
                    if (en is not null) allowed[param] = en.GetValueNames();
                }
            }
            int? max = allowed.TryGetValue("*SpeedDuplex", out var speeds) ? speeds.Select(SpeedDuplexMbps).Max() : null;
            list.Add(new NicDetail(n.Id, n.Name, n.Description, n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet",
                n.OperationalStatus == OperationalStatus.Up, n.OperationalStatus == OperationalStatus.Up ? n.Speed : 0, max, classKey, keywords, allowed)
            {
                DeviceInstanceId = Reg.HklmString(classKey, "DeviceInstanceID"),
                Characteristics = Reg.HklmInt(classKey, "Characteristics") ?? 0,
            });
        }
        return list;
    }

    // ---------------- startup programs (F16) ----------------

    private static List<string> ReadStartupPrograms(string? userSid)
    {
        var profile = userSid is null ? null : Reg.HklmString($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{userSid}", "ProfileImagePath");
        var scanner = new Startup.StartupScanner(new SystemRegistryRoots(userSid), new SystemTaskScheduler(), profile);
        // The three sources and the signature checks are independent: read side by side (the task list and
        // WinVerifyTrust are the slow parts).
        var runKeys = Task.Run(() => scanner.RunKeys().ToList());
        var folders = Task.Run(() => scanner.StartupFolders().ToList());
        var tasks = Task.Run(() => scanner.LogonTasks().ToList());
        Task.WaitAll(runKeys, folders, tasks);
        var entries = runKeys.Result.Concat(folders.Result).Concat(tasks.Result).Where(Startup.StartupTweaks.CountsForF16)
            .Where(e => !(e.Kind == Startup.StartupKind.LogonTask && e.Name.StartsWith(@"Microsoft\", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var names = entries.AsParallel().AsOrdered().WithDegreeOfParallelism(Startup.SignatureVerifier.Parallelism)
            .Where(e => e.RunsScriptHost || !Startup.SignatureVerifier.VerifyRemembered(e.ImagePath).IsMicrosoft)
            .Select(e => e.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        Startup.SignatureVerifier.SaveRemembered();
        return names;
    }

    // ---------------- MSI capability ----------------

    public const string MsiKeySuffix = @"Device Parameters\Interrupt Management\MessageSignaledInterruptProperties";

    private static List<MsiDevice> ReadMsiDevices(IReadOnlyList<GpuInfo>? gpus, IReadOnlyList<NicDetail> nics)
    {
        var candidates = new List<(string Id, string Name, string Kind)>();
        foreach (var g in gpus?.Where(g => g.Kind == GpuKind.Discrete) ?? []) candidates.Add((g.PnpDeviceId, g.Name, "gpu"));
        foreach (var n in nics.Where(n => n.DeviceInstanceId?.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) == true))
            candidates.Add((n.DeviceInstanceId!, n.Description, "nic"));

        var list = new List<MsiDevice>();
        foreach (var (id, name, kind) in candidates.DistinctBy(c => c.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (PciDevice.Locate(id) is not { } dev) continue;
            var value = Reg.HklmInt($@"SYSTEM\CurrentControlSet\Enum\{id}\{MsiKeySuffix}", "MSISupported");
            list.Add(new MsiDevice(id, name, kind, PciDevice.InterruptSupport(dev), PciDevice.InterruptMessageMaximum(dev), value is { } v ? (uint)v : null));
        }
        return list;
    }

    // ---------------- NVMe links ----------------

    private static List<NvmeLink> ReadNvmeLinks()
    {
        var list = new List<NvmeLink>();
        var nvme = Wmi.PhysicalDisks().Where(r => DiskCodes.Bus(r.Int("BusType")) == DiskBus.Nvme)
            // Pooled disks (Storage Spaces) can repeat or leave out the id: one name per id, never an exception.
            .Where(r => r.Str("DeviceId").Length > 0).GroupBy(r => r.Str("DeviceId")).ToDictionary(g => g.Key, g => g.First().Str("FriendlyName"));
        foreach (var d in Wmi.Query("SELECT Index, PNPDeviceID, Model FROM Win32_DiskDrive"))
        {
            if (!nvme.TryGetValue(d.Int("Index")?.ToString() ?? "", out var name)) continue;
            if (PciDevice.Locate(d.Str("PNPDeviceID")) is not { } dev) continue;
            // Walk up from the disk to the PCI NVMe controller.
            var node = dev;
            string? id = null;
            for (var i = 0; i < 6 && PciDevice.Parent(node) is { } parent; i++)
            {
                node = parent;
                id = PciDevice.InstanceId(node);
                if (id?.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) == true) break;
            }
            if (id is null || !id.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase)) continue;
            var port = PciDevice.Parent(node) is { } p && PciDevice.InstanceId(p)?.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) == true ? PciDevice.Link(p) : null;
            list.Add(new NvmeLink(name, id, PciDevice.Link(node), port));
        }
        return list;
    }

    // ---------------- overlays, printers ----------------

    private static List<string> RunningOverlays(CatalogData catalog)
    {
        var names = Process.GetProcesses().Select(p =>
        {
            using (p) return p.ProcessName;
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return catalog.Extras.OverlayProcesses.Where(o => names.Contains(o.Process)).Select(o => o.Name).Distinct().ToList();
    }

    // ---------------- NVIDIA ----------------

    /// <summary>The global driver settings, read at once; <see cref="NvidiaInfo"/> follows with the displays (<see cref="ReadNvidiaDisplays"/>).</summary>
    private sealed record NvidiaGlobals(uint? FrameRateLimit, uint? VSync, uint? PState, uint? BatteryBoost, uint? Vrr, bool SettingsRead)
    {
        public bool VrrSetByUser { get; init; }
        public uint? VrrRequest { get; init; }
    }

    private sealed record NvidiaDisplayStates(Dictionary<string, NvidiaVrr> Vrr, bool ScreensOff);

    private static NvidiaInfo? CombineNvidia(NvidiaGlobals? globals, NvidiaDisplayStates? displays, IReadOnlyList<DlssOverride>? dlss) =>
        globals is null ? null
            : new NvidiaInfo(Nvapi.DriverVersion(), globals.FrameRateLimit, globals.VSync, globals.PState, globals.BatteryBoost, globals.Vrr,
                displays?.Vrr ?? new Dictionary<string, NvidiaVrr>(StringComparer.OrdinalIgnoreCase))
            {
                SettingsRead = globals.SettingsRead, GsyncSetByUser = globals.VrrSetByUser, GsyncRequestState = globals.VrrRequest,
                ScreensOff = displays?.ScreensOff == true, DlssOverrides = dlss,
            };

    /// <summary>The VRR bits per NVIDIA display; needs the display probe, unlike the settings, which do not wait for it.</summary>
    private static NvidiaDisplayStates ReadNvidiaDisplays(IReadOnlyList<DisplayInfo>? displays)
    {
        var perDisplay = new Dictionary<string, NvidiaVrr>(StringComparer.OrdinalIgnoreCase);
        if (!Nvapi.Available) return new(perDisplay, false);
        foreach (var d in displays ?? [])
            if (d.AdapterVendor == Vendor.Nvidia && Nvapi.VrrInfo(d.GdiName) is { } v)
                perDisplay[d.GdiName] = new NvidiaVrr(v.Active, v.Possible, v.Requested, v.InVrrMode) { AdaptiveSyncDisabled = v.Possible && Nvapi.AdaptiveSyncDisabled(d.GdiName) };
        // Asked after the read and only for a display that answered "not possible": screens that are off answer that for
        // every monitor.
        return new(perDisplay, perDisplay.Values.Any(v => !v.Possible) && DisplayPower.ScreensOff() == true);
    }

    /// <summary>
    /// The profiles that replace the DLSS model: the global one and those of the installed games. A game without a value of
    /// its own follows the global profile and is not listed.
    /// </summary>
    private static List<DlssOverride> ReadDlssOverrides(SoftwareInfo? software)
    {
        if (!Nvapi.Available) return [];
        return Actions.SystemNvidiaSettings.ReadShared(s =>
        {
            var found = new List<DlssOverride>();
            void Add(IntPtr profile, string name, string? game)
            {
                // Only where the model is chosen: the fix writes it there. "Enable DLSS-SR override" is a setting of its own (the
                // driver's DLSS files instead of the game's), and how the two work together is not documented: it does not decide.
                if (s.GetOwn(profile, Nvapi.SettingDlssPreset) is { } preset and not 0)
                    found.Add(new DlssOverride(name, game, preset));
            }
            Add(s.BaseProfile(), "global", null);
            var seen = new HashSet<IntPtr>();
            foreach (var g in software?.Games ?? [])
                foreach (var exe in g.Executables)
                    if (s.ProfileForExe(exe, create: false) is var profile && profile != IntPtr.Zero && seen.Add(profile))
                        Add(profile, exe, g.Name);
            return found;
        });
    }

    /// <summary>
    /// The global frame rate limit as it is now and not as the shared session loaded it: the NVIDIA App may have changed it
    /// since. Null without an NVIDIA driver; the other settings are not in it.
    /// </summary>
    internal static NvidiaInfo? ReadFrameRateLimit()
    {
        Actions.SystemNvidiaSettings.ForgetReads();
        return CombineNvidia(ReadNvidiaSettings(), null, null);
    }

    /// <summary>
    /// Through the shared read session (<see cref="Actions.SystemNvidiaSettings.ReadShared"/>): the tweak detection that
    /// follows the scan reads the same database and finds it loaded.
    /// </summary>
    private static NvidiaGlobals? ReadNvidiaSettings()
    {
        if (!Nvapi.Available) return null;
        try
        {
            return Actions.SystemNvidiaSettings.ReadShared(s =>
            {
                // False when a global setting could not be read: its null then means "unknown", not the driver default.
                var settingsRead = true;
                var baseProfile = s.BaseProfile();
                // Not set anywhere is the driver default (null); any other failed status is a read that did not work.
                uint? Global(uint id)
                {
                    var status = s.GetStatus(baseProfile, id, out var value, out _);
                    if (status == Nvapi.Ok) return value;
                    if (status != Nvapi.SettingNotFound)
                    {
                        settingsRead = false;
                        Log.Warn("scan", $"NVAPI DRS setting 0x{id:X8}: status {status}");
                    }
                    return null;
                }
                var frl = Global(Nvapi.SettingFrameRateLimiter);
                var vsync = Global(Nvapi.SettingVSyncMode);
                var pstate = Global(Nvapi.SettingPreferredPState);
                var battery = s.GetEffective(baseProfile, Nvapi.SettingBatteryBoostFps);
                var vrrRead = s.GetStatus(baseProfile, Nvapi.SettingVrrMode, out var vrr, out _, out var vrrPredefined) == Nvapi.Ok;
                return new NvidiaGlobals(frl, vsync, pstate, battery, vrrRead ? vrr : null, settingsRead)
                {
                    VrrSetByUser = vrrRead && !vrrPredefined, VrrRequest = s.GetEffective(baseProfile, Nvapi.SettingVrrRequestState),
                };
            });
        }
        catch (Exception ex)
        {
            Log.Warn("scan", $"NVAPI DRS: {ex.Message}");
            return new NvidiaGlobals(null, null, null, null, null, SettingsRead: false);
        }
    }
}
