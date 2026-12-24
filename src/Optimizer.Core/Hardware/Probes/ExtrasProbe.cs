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
    public static TimeSpan PartTimeLimit { get; set; } = TimeSpan.FromSeconds(30);

    private const string NicClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";

    /// <param name="cpu">
    /// This and the other probe tasks are the scan's own, still running: a part that needs one of them waits for it, the
    /// rest start at once.
    /// </param>
    /// <param name="reuse">
    /// The previous result, after a change made by this app: parts that no tweak or fix can change (installed programs,
    /// drive health, shutdown history, the background process sample, AGESA, TPM, NVMe links) are taken from it
    /// instead of being read again.
    /// </param>
    /// <param name="stale">What changed since <paramref name="reuse"/> and is read again all the same.</param>
    public static HardwareExtras Read(CatalogData catalog, Task<CpuInfo?> cpu, Task<IReadOnlyList<GpuInfo>?> gpus, Task<FirmwareInfo?> firmware,
        Task<IReadOnlyList<DisplayInfo>?> displays, Task<ElevationInfo?> elevation, Task<SoftwareInfo?> software, HardwareExtras? reuse = null, StaleParts stale = StaleParts.None)
    {
        Task<T?> Part<T>(string part, Func<T> f) => Isolated(part, f, PartTimeLimit);
        // A part that needs another probe's result starts when that probe is done (without holding a thread meanwhile).
        async Task<T?> After<TProbe, T>(string part, Task<TProbe> probe, Func<TProbe, T> f)
        {
            var result = await probe.ConfigureAwait(false);
            return await Part(part, () => f(result)).ConfigureAwait(false);
        }
        Task<T?> Reused<T>(T? value) => Task.FromResult(value);

        // The elevation probe answers at once; the user's programs and startup entries need its SID.
        var info = elevation.GetAwaiter().GetResult();
        var elevated = info?.IsElevated == true;
        var userSid = info?.SessionUserSid ?? info?.ProcessUserSid;

        var nics = Part("nics", ReadNics);
        var agesa = reuse is not null ? Reused(reuse.Agesa is { } v ? (Version: v, Source: reuse.AgesaSource ?? "") : ((Version Version, string Source)?)null)
            : After("agesa", cpu, c => c?.Vendor == Vendor.Amd ? FindAgesa(FirmwareExtras.SmbiosStrings()) : null);
        // Read with the rest of the TPM in the firmware probe (one Win32_Tpm query per scan).
        var tpm = After("tpm", firmware, f => f?.TpmManufacturer);
        var trim = Part("trim", () => new TrimSetting(Reg.HklmInt(@"SYSTEM\CurrentControlSet\Control\FileSystem", "DisableDeleteNotification")));
        var secureBoot = elevated
            ? After("secureboot", firmware, f => f?.SecureBoot != TriState.Yes ? null : reuse is not null ? reuse.SecureBootCerts : FirmwareExtras.ReadSecureBootCerts())
            : Reused<SecureBootCerts>(null);
        var overlay = Part("overlay", FirmwareExtras.EffectiveOverlay);
        var wifi = Part("wifi", Wlan.Connections);
        var nvme = reuse is not null ? Reused(reuse.NvmeLinks) : Part<IReadOnlyList<NvmeLink>>("nvme", ReadNvmeLinks);
        var overlays = Part("overlays", () => RunningOverlays(catalog));
        var services = Part("services", () => catalog.Extras.AllServiceNames
            .Where(s => Reg.HklmKeyExists($@"SYSTEM\CurrentControlSet\Services\{s}")).ToHashSet(StringComparer.OrdinalIgnoreCase));
        // The driver settings open at once; only the G-SYNC state per display waits for the display probe.
        var nvidia = Part("nvidia", ReadNvidiaSettings);
        var nvidiaDisplays = After("nvidia displays", displays, ReadNvidiaDisplays);
        var nvidiaDlss = After("nvidia dlss", software, ReadDlssOverrides);
        var programs = reuse is not null && !stale.HasFlag(StaleParts.Programs) ? Reused(reuse.Programs) : Part("programs", () => InstalledPrograms.Read(userSid));
        var startup = Part("startup", () => ReadStartupPrograms(userSid));
        var edge = Part("edge", () => EdgeProfiles.HasMicrosoftAccount(userSid));
        var disks = reuse is not null ? Reused(reuse.DiskHealth) : Part("diskhealth", Tools.DiskHealthReader.Read);
        var virtualization = Part("virtualization", StabilityProbe.ReadVirtualization);
        // The event logs: no change of this app adds a fault within seconds.
        var stability = reuse is not null ? Reused(new Stability.StabilityRead(reuse.UnexpectedShutdowns, reuse.Stability))
            : Part("stability", () => Stability.StabilityReader.Read(new Stability.WindowsEventLog(), Stability.SystemDevices.Create()));
        var devices = Part("devices", ProblemDevices.Read);
        var usb = Part("usb", UsbDevices.Read);
        var power = reuse is not null ? Reused(reuse.PowerHistory) : Part("power history", () => PowerProbe.HasBattery() ? Stability.PowerHistory.Read(new Stability.WindowsEventLog()) : null);
        var protection = Part("protection", () => ProtectionProbe.Read(catalog, userSid, elevated, reuse?.Protection, PartRunner.Instance, stale));
        var throttle = Part("throttle", () => (IReadOnlyList<Tools.ThrottleResult>)Tools.HealthStore.LoadThrottles(Tools.HealthStore.DefaultFolder)
            // A cooling test that ended at once at the limit shows on the Performance page only.
            .Where(r => r.Samples >= Tools.ThrottleResult.MinSamples).ToList());
        var nicList = nics.GetAwaiter().GetResult() ?? [];
        var msi = After("msi", gpus, g => ReadMsiDevices(g, nicList));
        Task.WaitAll(agesa, tpm, trim, secureBoot, overlay, wifi, nvme, overlays, services, nvidia, nvidiaDisplays, nvidiaDlss, programs, startup, edge, disks, virtualization, stability, devices,
            usb, power, throttle, msi, protection);

        return new HardwareExtras
        {
            TpmManufacturer = tpm.Result,
            Agesa = agesa.Result?.Version,
            AgesaSource = agesa.Result?.Source,
            Trim = trim.Result,
            SecureBootCerts = secureBoot.Result,
            PowerOverlay = overlay.Result,
            Nics = nicList,
            MsiDevices = msi.Result ?? [],
            Wifi = wifi.Result ?? [],
            NvmeLinks = nvme.Result ?? [],
            RunningOverlays = overlays.Result ?? [],
            OverlaysUnread = overlays.Result is null,
            ServicesPresent = services.Result ?? new HashSet<string>(),
            Nvidia = CombineNvidia(nvidia.Result, nvidiaDisplays.Result, nvidiaDlss.Result),
            Programs = programs.Result ?? [],
            StartupPrograms = startup.Result,
            EdgeMicrosoftProfile = edge.Result,
            DiskHealth = disks.Result ?? [],
            // A quick rescan keeps the last read, and with it whether that read failed.
            DiskHealthUnread = reuse is not null ? reuse.DiskHealthUnread : disks.Result is null,
            Virtualization = virtualization.Result,
            UnexpectedShutdowns = stability.Result?.Shutdowns,
            Stability = stability.Result?.Data,
            OwnChanges = reuse?.OwnChanges,
            ProblemDevices = devices.Result,
            UsbDevices = usb.Result,
            PowerHistory = power.Result,
            // The 3 second sample runs after the scan (HardwareScanner); a rescan after a change keeps the last one.
            BackgroundCpu = reuse?.BackgroundCpu,
            LastThrottle = throttle.Result?.FirstOrDefault(),
            PreviousThrottle = Tools.HealthStore.Before(throttle.Result ?? []),
            LastGameThrottle = throttle.Result?.FirstOrDefault(r => !r.OwnLoad),
            Protection = protection.Result,
        };
    }

    private static Task<T?> Isolated<T>(string part, Func<T> f, TimeSpan limit) => Limited(part, Task.Run(() =>
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            return f();
        }
        catch (Exception ex)
        {
            Log.Warn("scan", $"extras/{part}: {ex.Message}");
            return default;
        }
        finally
        {
            // Slow parts are worth knowing about: the extras are on the scan's critical path.
            if (watch.ElapsedMilliseconds > 250) Log.Debug("scan", $"extras/{part} took {watch.ElapsedMilliseconds} ms");
        }
    }), limit);

    private static async Task<T?> Limited<T>(string part, Task<T?> work, TimeSpan limit)
    {
        try
        {
            return await work.WaitAsync(limit).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            Log.Warn("scan", $"extras/{part}: no answer within {limit.TotalSeconds:0} s");
            return default;
        }
    }

    /// <summary>
    /// For a part that has parts of its own (<see cref="ProtectionProbe"/>). They get a little less time than the whole, so
    /// one that hangs leaves the others their results.
    /// </summary>
    private sealed class PartRunner : IPartRunner
    {
        public static readonly PartRunner Instance = new();

        public Task<T?> Run<T>(string part, Func<T?> read) where T : class => Isolated(part, read, PartTimeLimit * 0.9);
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
