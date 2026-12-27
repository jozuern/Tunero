using System.IO;
using Microsoft.Win32;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Power;

// Also compiled into Optimizer.App.Tests (a linked file), so it uses only Core's public types and names System.IO itself
// (a WPF project has no implicit using for it).
namespace Optimizer.Core.Tests;

/// <summary>Registry sandbox under HKCU\Software\TuneroTest\&lt;guid&gt; with HKLM and HKU subtrees. Deleted on dispose.</summary>
internal sealed class SandboxRegistry : IRegistryRoots, IDisposable
{
    private readonly string _root = $@"Software\TuneroTest\{Guid.NewGuid():N}";

    private int _holds;

    /// <summary>How often the Default profile was "loaded" (a hold while none was open).</summary>
    public int DefaultProfileLoads { get; private set; }

    public RegistryKey? Open(Hive hive, string path, bool writable, bool create = false)
    {
        // As on a real PC: the Default profile is there only inside a hold.
        if (hive == Hive.DefaultUser && _holds == 0) throw new InvalidOperationException("The Default profile is opened outside a hold.");
        var full = $@"{PathOf(hive)}\{path}";
        return create ? Registry.CurrentUser.CreateSubKey(full, writable) : Registry.CurrentUser.OpenSubKey(full, writable);
    }

    /// <summary>Where a hive of the sandbox is, below HKEY_CURRENT_USER.</summary>
    public string PathOf(Hive hive) => $@"{_root}\{hive switch { Hive.Machine => "HKLM", Hive.User => "HKU", Hive.SignInScreen => "HKUDOT", _ => "HKDEF" }}";

    public string DisplayRoot(Hive hive) => hive switch { Hive.Machine => "HKLM", Hive.User => "HKU\\TEST", Hive.SignInScreen => @"HKU\.DEFAULT", _ => @"Default\NTUSER.DAT" };

    /// <summary>Runs at each <see cref="Flush"/>: what the records on the disk say at that moment.</summary>
    public Action? Flushing { get; set; }

    public void Flush() => Flushing?.Invoke();

    /// <summary>Set to make loading the Default profile fail with this message (regedit has it loaded, the file is missing).</summary>
    public string? LoadFails { get; set; }

    public IDisposable? Hold(Hive hive)
    {
        if (hive != Hive.DefaultUser) return null;
        if (_holds == 0 && LoadFails is { } error) throw new InvalidOperationException(error);
        if (_holds++ == 0) DefaultProfileLoads++;
        return new Release(this);
    }

    private sealed class Release(SandboxRegistry owner) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            owner._holds--;
        }
    }

    /// <summary>
    /// Every key of the sandbox by its path, without the hives and the keys directly under them (SOFTWARE, SYSTEM): those
    /// always exist on a real PC, so an undo never removes them, but the sandbox starts without them.
    /// </summary>
    public IReadOnlyList<string> Keys()
    {
        var keys = new List<string>();
        void Add(RegistryKey parent, string path, int depth)
        {
            foreach (var name in parent.GetSubKeyNames())
            {
                var full = path.Length == 0 ? name : $@"{path}\{name}";
                if (depth > 1) keys.Add(full);
                using var key = parent.OpenSubKey(name);
                if (key is not null) Add(key, full, depth + 1);
            }
        }
        using var root = Registry.CurrentUser.OpenSubKey(_root);
        if (root is not null) Add(root, "", 0);
        return keys;
    }

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
}

internal sealed class FakeServices : IServiceManager
{
    public Dictionary<string, ServiceStart> Start { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> FailOnWrite { get; } = new(StringComparer.OrdinalIgnoreCase);

    public ServiceStart? GetStartType(string name) => Start.TryGetValue(name, out var s) ? s : null;

    public Dictionary<string, bool> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool? IsRunning(string name) => Running.TryGetValue(name, out var r) ? r : null;

    /// <summary>The delayed start flags by name. Like Windows' own: setting Automatic or Automatic (delayed) writes it, the other start types leave it.</summary>
    public Dictionary<string, bool> Delayed { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool? IsDelayed(string name) => Start.ContainsKey(name) && Delayed.TryGetValue(name, out var d) ? d : null;

    public void SetDelayed(string name, bool delayed) => Delayed[name] = delayed;

    /// <summary>What Windows has registered, for the dependencies.</summary>
    public List<ServiceConfig> Registered { get; } = [];

    public IReadOnlyList<ServiceConfig> Configs() => Registered;

    /// <summary>Services that do not start or stop when they are told to (a device is gone, others need them).</summary>
    public HashSet<string> Stubborn { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool TryStart(string name) => Control(name, running: true);

    public bool TryStop(string name) => Control(name, running: false);

    // Windows refuses to start a service that is turned off, or that needs one that is.
    private bool Control(string name, bool running)
    {
        if (Stubborn.Contains(name) || !Start.TryGetValue(name, out var start) || (running && (start == ServiceStart.Disabled || NeedsOneThatIsOff(name)))) return false;
        Running[name] = running;
        return true;
    }

    private bool NeedsOneThatIsOff(string name) =>
        Registered.Find(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.DependsOn?.Any(d => GetStartType(d) == ServiceStart.Disabled) == true;

    /// <summary>Like the real adapter: a service that is not there (never seeded in <see cref="Start"/>) cannot be opened.</summary>
    public void SetStartType(string name, ServiceStart start)
    {
        if (FailOnWrite.Contains(name)) throw new InvalidOperationException($"access denied: {name}");
        if (!Start.ContainsKey(name)) throw new InvalidOperationException($"Cannot open service \"{name}\"");
        Start[name] = start;
        if (start is ServiceStart.Automatic or ServiceStart.AutomaticDelayed && Delayed.ContainsKey(name)) Delayed[name] = start == ServiceStart.AutomaticDelayed;
    }
}

internal sealed class FakePower : IPowerManager
{
    public static readonly Guid Balanced = PowerAliases.Resolve("balanced");
    public static readonly Guid High = PowerAliases.Resolve("highPerformance");

    public Guid Active { get; set; } = Balanced;
    public Dictionary<Guid, string> SchemeNames { get; } = new() { [Balanced] = "Balanced", [High] = "High performance" };
    public Dictionary<(Guid, Guid, Guid), uint> Ac { get; } = [];
    public Dictionary<(Guid, Guid, Guid), uint> Dc { get; } = [];
    /// <summary>Each export with the mains values the file would hold: a copy, so a test sees whether it came before the change.</summary>
    public List<(string File, Dictionary<(Guid, Guid, Guid), uint> Ac)> Exports { get; } = [];

    public Guid ActiveScheme() => Active;
    public uint? ReadAc(Guid s, Guid g, Guid k) => SchemeNames.ContainsKey(s) ? Ac.GetValueOrDefault((s, g, k), 50u) : null;
    public uint? ReadDc(Guid s, Guid g, Guid k) => SchemeNames.ContainsKey(s) ? Dc.GetValueOrDefault((s, g, k), 50u) : null;
    public void WriteAc(Guid s, Guid g, Guid k, uint v) => Ac[(s, g, k)] = v;
    public void WriteDc(Guid s, Guid g, Guid k, uint v) => Dc[(s, g, k)] = v;
    public void SetActive(Guid s) => Active = s;
    public bool SchemeExists(Guid s) => SchemeNames.ContainsKey(s);

    public Guid Duplicate(Guid source, string name)
    {
        var id = Guid.NewGuid();
        SchemeNames[id] = name;
        return id;
    }

    public void Delete(Guid s) => SchemeNames.Remove(s);
    public IReadOnlyList<(Guid Id, string Name)> Schemes() => SchemeNames.Select(kv => (kv.Key, kv.Value)).ToList();
    public void Export(Guid scheme, string file) => Exports.Add((file, new(Ac)));

    public bool? Hibernation { get; set; } = true;
    public bool? HibernationSupported() => Hibernation;
}

/// <summary>The settings a fake Windows knows: a processor mode with choices, a hidden time with a range, sleep, one without stated values, and one outside every group.</summary>
internal sealed class FakePowerSettings : IPowerSettingReader
{
    public static readonly Guid Processor = PowerAliases.Resolve("SUB_PROCESSOR"), Boost = PowerAliases.Resolve("PERFBOOSTMODE");
    public static readonly Guid CheckTime = new("4d2b0152-7d5c-498b-88e2-34345392a2c5"), Unstated = new("4009efa7-e72d-4cba-9edf-91084ea8cbc3");
    public static readonly Guid Password = new("0e796bdb-100d-47d6-a2d5-f7d2daa51f51");
    private static readonly Guid Sleep = PowerAliases.Resolve("SUB_SLEEP"), SleepAfter = PowerAliases.Resolve("STANDBYIDLE");

    public List<PowerGroupInfo> Settings { get; } =
    [
        new(Hardware.Probes.PowerProbe.NoSubgroup, "", "",
            [new(Hardware.Probes.PowerProbe.NoSubgroup, Password, "Require a password on wakeup", "", true, null, [new(0, "No", ""), new(1, "Yes", "")])]),
        new(Processor, "Processor power management", "Power management settings for the processor",
        [
            new(Processor, Boost, "Processor performance boost mode", "How the processor boosts", true, null, [new(0, "Disabled", "No boost"), new(1, "Enabled", ""), new(2, "Aggressive", "")]),
            new(Processor, CheckTime, "Processor performance time check interval", "", true, new PowerSettingRange(1, 5000, 1, "Milliseconds"), []),
            new(Processor, Unstated, "Threshold without stated values", "", true, null, []),
        ]),
        new(Sleep, "Sleep", "", [new(Sleep, SleepAfter, "Sleep after", "", false, new PowerSettingRange(0, uint.MaxValue, 1, "Seconds"), [])]),
    ];

    public Guid? Type { get; set; } = FakePower.Balanced;
    public Dictionary<Guid, (uint? Mains, uint? Battery)> Shipped { get; } = [];
    public HashSet<(Guid Setting, bool Battery)> Policies { get; } = [];
    public List<string> Languages { get; } = [];

    public IReadOnlyList<PowerGroupInfo> Groups(Guid plan, string language)
    {
        Languages.Add(language);
        return Settings;
    }

    /// <summary>None unless a test wants the words: every other test then sees the numbers.</summary>
    public bool Describes { get; set; }
    public PowerSettingInfo? Describe(Guid group, Guid setting, string language) =>
        Describes ? Settings.FirstOrDefault(g => g.Id == group)?.Settings.FirstOrDefault(s => s.Id == setting) : null;
    public Guid? TypeOf(Guid plan) => Type;
    public (uint? Mains, uint? Battery) Defaults(Guid planType, Guid group, Guid setting) => Shipped.GetValueOrDefault(setting);
    public bool SetByPolicy(Guid setting, bool battery) => Policies.Contains((setting, battery));
}

internal sealed class FakeBcd : IBcdStore
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Each export with the values the file would hold: a copy, so a test sees whether it came before the change.</summary>
    public List<(string File, Dictionary<string, string> Values)> Exports { get; } = [];
    public IReadOnlyDictionary<string, string> CurrentValues() => Values;
    public void Set(string element, string value) => Values[element] = value;
    public void Delete(string element) => Values.Remove(element);
    public void Export(string file) => Exports.Add((file, new(Values, Values.Comparer)));
}

internal sealed class FakeTasks : ITaskScheduler
{
    public Dictionary<string, bool> Enabled { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool? IsEnabled(string path) => Enabled.TryGetValue(path, out var e) ? e : null;

    /// <summary>Like the real adapter: a task that is not there is not created.</summary>
    public void SetEnabled(string path, bool enabled)
    {
        if (!Enabled.ContainsKey(path) && !Xml.ContainsKey(path) && !Listed.Any(t => t.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"no task {path}");
        if (Denied.Contains(path)) throw new ChangeRefusedException(TargetText.Of("refused.task"), new UnauthorizedAccessException());
        if (!Stubborn.Contains(path)) Enabled[path] = enabled;
    }

    /// <summary>Tasks whose folder an administrator may not write to.</summary>
    public HashSet<string> Denied { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Tasks that take a change without an error and stay as they are.</summary>
    public HashSet<string> Stubborn { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How often a page asked for the tasks as they are now.</summary>
    public int Forgotten { get; private set; }

    public void ForgetList() => Forgotten++;

    public List<ScheduledTaskInfo> Listed { get; } = [];
    public IReadOnlyList<ScheduledTaskInfo> List() => Listed.Select(t => t with { Enabled = Enabled.GetValueOrDefault(t.Path, t.Enabled) }).ToList();

    /// <summary>Registered tasks by path, as their exported XML.</summary>
    public Dictionary<string, string> Xml { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? ExportXml(string path) => Xml.GetValueOrDefault(path);

    /// <summary>Owner and permissions by path, as SDDL.</summary>
    public Dictionary<string, string> Security { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? SecurityDescriptor(string path) => Security.GetValueOrDefault(path);

    public void Delete(string path)
    {
        if (!Xml.Remove(path)) throw new InvalidOperationException($"no task {path}");
        Enabled.Remove(path);
    }

    public void Register(string path, string xml) => Xml[path] = xml;
}

internal sealed class FakeDisplays : IDisplayManager
{
    public Dictionary<string, int> Refresh { get; } = [];
    public Dictionary<string, (int Width, int Height)> Size { get; } = [];
    public int? CurrentRefresh(string gdi) => Refresh.TryGetValue(gdi, out var r) ? r : null;

    /// <summary>GDI name -> device path of the monitor that has it now.</summary>
    public Dictionary<string, string> Monitors { get; } = [];
    public string? NameOf(string monitor) => Monitors.FirstOrDefault(m => m.Value == monitor).Key;

    public void SetRefresh(string gdi, int hz)
    {
        Connected(gdi);
        Refresh[gdi] = hz;
    }

    // Like the real adapter: a display that is not connected (never seeded in Refresh, or removed) is not found.
    private void Connected(string gdi)
    {
        if (!Refresh.ContainsKey(gdi)) throw new InvalidOperationException($"Display {gdi} not found");
    }
}

internal sealed class FakeProcesses : IProcessRunner
{
    public List<string> Calls { get; } = [];
    public bool MemoryCompression { get; set; } = true;

    /// <summary>Like real Windows: Enable/Disable-MMAgent only change the setting for the next start (see <see cref="Restart"/>).</summary>
    public bool MemoryCompressionAfterRestart { get; set; }

    private bool? _pendingMemoryCompression;

    /// <summary>Optional responder for other commands (dism, net, powershell scripts).</summary>
    public Func<string, string, (int, string)?>? Handler { get; set; }

    public (int ExitCode, string Output) Run(string file, string arguments, TimeSpan? timeout = null)
    {
        Calls.Add($"{file} {arguments}");
        if (Handler?.Invoke(file, arguments) is { } handled) return handled;
        if (arguments.Contains("(Get-MMAgent)")) return (0, MemoryCompression ? "True" : "False");
        if (arguments.Contains("Disable-MMAgent")) SetMemoryCompression(false);
        if (arguments.Contains("Enable-MMAgent")) SetMemoryCompression(true);
        return (0, "");
    }

    /// <summary>A streaming run (<see cref="RunAsync"/>) as the fake was asked for it, with the environment it would get.</summary>
    public sealed record StreamRun(string File, string Arguments, TimeSpan? Timeout, RunOptions? Options, IDictionary<string, string?> Environment);

    public List<StreamRun> Streams { get; } = [];

    /// <summary>Responder for streaming runs (it may write the files the tool would): exit code and printed lines; null: exit 0, nothing printed.</summary>
    public Func<string, string, (int ExitCode, string[] Lines)?>? StreamHandler { get; set; }

    /// <summary>The streaming tool does not end on its own: only a cancellation or its time limit end it, as with the real runner.</summary>
    public bool Hangs { get; set; }

    /// <summary>How often a hanging tool was ended (stopped or timed out).</summary>
    public int Ended { get; private set; }

    private readonly TaskCompletionSource _hanging = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes once a hanging tool runs: the moment a test presses Stop.</summary>
    public Task Hanging => _hanging.Task;

    /// <summary>
    /// The streaming run without a process: records it, calls <see cref="RunOptions.Started"/>, reports the handler's
    /// lines and returns its exit code. With <see cref="Hangs"/> it keeps running until <paramref name="ct"/> is cancelled
    /// (<see cref="OperationCanceledException"/>) or <paramref name="timeout"/> is up (<see cref="TimeoutException"/>).
    /// </summary>
    public async Task<int> RunAsync(string file, string arguments, TimeSpan? timeout, CancellationToken ct, IProgress<string>? lines, RunOptions? options = null)
    {
        Calls.Add($"{file} {arguments}");
        var env = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        options?.Environment?.Invoke(env);
        Streams.Add(new StreamRun(file, arguments, timeout, options, env));
        ct.ThrowIfCancellationRequested();
        options?.Started?.Invoke();
        var (code, printed) = StreamHandler?.Invoke(file, arguments) ?? (0, []);
        foreach (var line in printed) lines?.Report(line);
        if (!Hangs) return code;
        _hanging.TrySetResult();
        try
        {
            await Task.Delay(timeout ?? Timeout.InfiniteTimeSpan, ct);
        }
        catch (OperationCanceledException)
        {
            Ended++;
            throw;
        }
        Ended++;
        throw new TimeoutException($"{Path.GetFileName(file)} {arguments} timed out");
    }

    private void SetMemoryCompression(bool on)
    {
        if (MemoryCompressionAfterRestart) _pendingMemoryCompression = on;
        else MemoryCompression = on;
    }

    /// <summary>Simulated restart: pending settings take effect.</summary>
    public void Restart()
    {
        if (_pendingMemoryCompression is { } on) MemoryCompression = on;
        _pendingMemoryCompression = null;
    }
}

internal sealed class FakePowerMode : IPowerModeManager
{
    public Guid? Current { get; set; } = Guid.Empty;
    public Guid? Read() => Current;
    public void Write(Guid overlay) => Current = overlay;
    public bool? Battery { get; set; } = false;
    public bool? OnBattery() => Battery;
}

internal sealed class FakeDevices : IDeviceManager
{
    public List<string> Restarts { get; } = [];
    public bool Fail { get; set; }

    public void Restart(string id)
    {
        if (Fail) throw new InvalidOperationException("device busy");
        Restarts.Add(id);
    }
}

internal sealed class FakeNetwork(SandboxRegistry registry) : INetworkManager
{
    public void SetDns(string interfaceGuid, string[]? servers) =>
        RegistryValue.Write(registry, Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{interfaceGuid}", "NameServer", "string",
            servers is null ? "" : string.Join(",", servers));

    /// <summary>Windows refuses new IPv6 servers (setting them back to automatic still works).</summary>
    public bool RefuseIpv6 { get; set; }

    public void SetDns6(string interfaceGuid, string[]? servers)
    {
        if (RefuseIpv6 && servers is not null) throw new InvalidOperationException("SetInterfaceDnsSettings returned 5");
        RegistryValue.Write(registry, Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\{interfaceGuid}", "NameServer", "string",
            servers is null ? "" : string.Join(",", servers));
    }

    /// <summary>The DoH servers Windows knows; null = the list cannot be read.</summary>
    public Dictionary<string, bool>? Doh { get; set; } = [];

    /// <summary>How often the DoH list was read (the scan shares one read through <see cref="ReadCache"/>).</summary>
    public int DohReads { get; private set; }

    public IReadOnlyDictionary<string, bool>? DohServers()
    {
        DohReads++;
        return Doh is null ? null : new Dictionary<string, bool>(Doh);
    }
}

/// <summary>Reads the memory compression state the fake MMAgent cmdlets change (<see cref="FakeProcesses"/>).</summary>
internal sealed class FakeMemoryAgent(FakeProcesses processes) : IMemoryAgent
{
    public bool? MemoryCompression() => processes.MemoryCompression;
}

internal sealed class FakeNvidia : INvidiaSettings
{
    public bool Available { get; set; } = true;
    public Dictionary<(string, uint), uint> Values { get; } = [];
    public uint? ReadOwn(string profile, uint id) => Values.TryGetValue((profile, id), out var v) ? v : null;

    public void Write(string profile, uint id, uint? value)
    {
        if (value is { } v) Values[(profile, id)] = v;
        else Values.Remove((profile, id));
    }
}

internal sealed class FakeAccessibility : IAccessibilitySettings
{
    /// <summary>Windows defaults: Sticky Keys 510, Filter Keys 126, Toggle Keys 62 (shortcut bit 0x4 set in all three).</summary>
    public Dictionary<AccessibilityFeature, uint> Flags { get; } = new()
    {
        [AccessibilityFeature.StickyKeys] = 510, [AccessibilityFeature.FilterKeys] = 126, [AccessibilityFeature.ToggleKeys] = 62,
    };

    /// <summary>The app runs as another account than the session user: nothing can be read.</summary>
    public bool Unavailable { get; set; }

    public uint? GetFlags(AccessibilityFeature feature) => Unavailable ? null : Flags[feature];
    public void SetFlags(AccessibilityFeature feature, uint flags) => Flags[feature] = flags;
}

internal sealed class FakeSystemParameters : ISystemParameters
{
    /// <summary>Windows defaults: both 400 ms.</summary>
    public Dictionary<SystemParameter, uint> Values { get; } = new() { [SystemParameter.MenuShowDelay] = 400, [SystemParameter.MouseHoverTime] = 400 };

    /// <summary>The app runs as another account than the session user: nothing can be read.</summary>
    public bool Unavailable { get; set; }

    public uint? Get(SystemParameter parameter) => Unavailable ? null : Values[parameter];
    public void Set(SystemParameter parameter, uint value) => Values[parameter] = value;
}

internal sealed class FakeRestorePoints : IRestorePoints
{
    public bool? Enabled { get; set; } = true;
    public int Created { get; private set; }
    public bool? IsEnabled() => Enabled;
    public void Enable(int maxPercent = 5) => Enabled = true;

    /// <summary>System Restore is on, but creating the point fails (disk full, the service refuses).</summary>
    public bool CreateFails { get; set; }

    public Task<bool> CreateAsync(string description)
    {
        Created++;
        return Task.FromResult(Enabled == true && !CreateFails);
    }
}

/// <summary>
/// The cross-process change lock without a file in the real data folder: one holder at a time, as the lock file allows
/// (also within one process); <see cref="HeldByOther"/> plays another Tunero that holds it.
/// </summary>
internal sealed class FakeChangeLock : Platform.IChangeLock
{
    private int _held;

    public bool HeldByOther { get; set; }

    /// <summary>How often the lock was taken.</summary>
    public int Taken { get; private set; }

    public bool IsHeld => Volatile.Read(ref _held) == 1;

    public IDisposable? TryAcquire(TimeSpan wait)
    {
        if (HeldByOther || Interlocked.CompareExchange(ref _held, 1, 0) != 0) return null;
        Taken++;
        return new Release(this);
    }

    private sealed class Release(FakeChangeLock owner) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) Volatile.Write(ref owner._held, 0);
        }
    }
}

/// <summary>Everything an engine test needs, disposed together.</summary>
internal sealed class EngineFixture : IDisposable
{
    public FakeChangeLock ChangeLock { get; } = new();
    public SandboxRegistry Registry { get; } = new();
    public FakeServices Services { get; } = new();
    public FakePower Power { get; } = new();
    public FakePowerSettings PowerSettings { get; } = new();
    public FakeBcd Bcd { get; } = new();
    public FakeTasks Tasks { get; } = new();
    public FakeDisplays Displays { get; } = new();
    public FakeProcesses Processes { get; } = new();
    public FakeRestorePoints RestorePoints { get; } = new();
    public FakePowerMode PowerMode { get; } = new();
    public FakeDevices Devices { get; } = new();
    public FakeNvidia Nvidia { get; } = new();
    public FakeAccessibility Accessibility { get; } = new();
    public FakeSystemParameters SystemParameters { get; } = new();
    public FakeNetwork Network { get; }
    public string BackupRoot { get; } = Path.Combine(Path.GetTempPath(), "pco-test-" + Guid.NewGuid().ToString("N"));
    /// <summary>Programs a task of the app may not start elevated (a folder users can change, a file that is gone).</summary>
    public HashSet<string> UntrustedPrograms { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>An organization manages this PC (<see cref="ActionContext.IsManaged"/>).</summary>
    public bool Managed { get; set; }

    public ActionContext Context { get; }
    public BackupStore Store { get; }
    public Tweaks.TweakEngine Engine { get; }

    /// <summary>The adapters of the fixture that use IPv6; none unless a test adds them.</summary>
    public List<string> Ipv6Nics { get; } = [];

    private readonly IReadOnlyList<string> _nics;
    private readonly FakeMemoryAgent _memoryAgent;

    public EngineFixture(params string[] nics)
    {
        Network = new FakeNetwork(Registry);
        _nics = nics;
        _memoryAgent = new FakeMemoryAgent(Processes);
        Context = ContextWith();
        Store = new BackupStore(BackupRoot, secure: false);
        Engine = new Tweaks.TweakEngine(Context, Store, RestorePoints, "test", 26300);
    }

    /// <summary>
    /// A context on this fixture's fakes, as <see cref="Context"/> is, with another service manager, power manager or list
    /// of connected adapters where one is given: every other member (system parameters, the elevated-start check, the
    /// export folder) stays the fixture's, so an engine on it differs from <see cref="Engine"/> only in what the test swaps.
    /// </summary>
    public ActionContext ContextWith(IServiceManager? services = null, IPowerManager? power = null, IReadOnlyList<string>? nics = null, Func<bool>? managed = null) => new()
    {
        Registry = Registry,
        Services = services ?? Services,
        Power = power ?? Power,
        PowerSettings = PowerSettings,
        Bcd = Bcd,
        Tasks = Tasks,
        Displays = Displays,
        Processes = Processes,
        PowerMode = PowerMode,
        Devices = Devices,
        Network = Network,
        MemoryAgent = _memoryAgent,
        Nvidia = Nvidia,
        Accessibility = Accessibility,
        SystemParameters = SystemParameters,
        ExportFolder = BackupRoot,
        NetworkInterfaceIds = nics ?? _nics,
        Ipv6InterfaceIdsSource = () => Ipv6Nics,
        MayStartElevated = program => !UntrustedPrograms.Contains(program),
        IsManaged = managed ?? (() => Managed),
    };

    public void Dispose()
    {
        Registry.Dispose();
        TestFolders.Delete(BackupRoot);
    }
}

/// <summary>The command-line tools the actions call (DISM, powercfg, the DoH cmdlet), as the real ones answer.</summary>
internal sealed class FakeSystemTools(EngineFixture fx)
{
    private bool _reserved = true;
    private readonly Dictionary<string, string> _features = new(StringComparer.OrdinalIgnoreCase) { ["Microsoft-Hyper-V-All"] = "Disabled" };
    private readonly Dictionary<string, string> _capabilities = new(StringComparer.OrdinalIgnoreCase) { ["Media.WindowsMediaPlayer~~~~0.0.12.0"] = "Installed" };

    /// <summary>Reserved storage as DISM reports it (on, as on a new installation).</summary>
    public bool ReservedStorage { get => _reserved; set => _reserved = value; }

    public (int, string)? Run(string file, string args)
    {
        string? Arg(string name) => args.Split(' ').FirstOrDefault(a => a.StartsWith(name, StringComparison.OrdinalIgnoreCase))?[name.Length..];
        if (file == "dism.exe" && args.Contains("/Get-ReservedStorageState")) return (0, $"Reserved storage is {(_reserved ? "enabled" : "disabled")}.");
        if (file == "dism.exe" && args.Contains("/Set-ReservedStorageState"))
        {
            _reserved = args.Contains("/State:Enabled");
            return (0, "");
        }
        if (file == "dism.exe" && Arg("/FeatureName:") is { } feature)
        {
            if (args.Contains("/Get-FeatureInfo")) return _features.TryGetValue(feature, out var s) ? (0, $"Feature Name : {feature}\nState : {s}\n") : (1, "");
            _features[feature] = args.Contains("/Enable-Feature") ? "Enabled" : "Disabled";
            return (3010, "");
        }
        if (file == "dism.exe" && Arg("/CapabilityName:") is { } capability)
        {
            if (args.Contains("/Get-CapabilityInfo")) return _capabilities.TryGetValue(capability, out var s) ? (0, $"Capability Identity : {capability}\nState : {s}\n") : (1, "");
            _capabilities[capability] = args.Contains("/Add-Capability") ? "Installed" : "Not Present";
            return (0, "");
        }
        if (file == "powercfg.exe" && args.StartsWith("/hibernate", StringComparison.Ordinal))
        {
            const string power = @"SYSTEM\CurrentControlSet\Control\Power";
            void Write(string name, string value) => RegistryValue.Write(fx.Registry, Hive.Machine, power, name, "dword", value);
            switch (args.Split(' '))
            {
                case [_, "on" or "off"]:
                    // Windows makes a file of its own size: nothing is left of one the user chose.
                    using (var key = fx.Registry.Open(Hive.Machine, power, writable: true, create: true)!)
                        foreach (var name in new[] { "HiberFileSizePercent", "HiberFileType" }) key.DeleteValue(name, throwOnMissingValue: false);
                    Write("HibernateEnabled", args.EndsWith("on", StringComparison.Ordinal) ? "1" : "0");
                    return (0, "");
                case [_, "/size", var size]:
                    Write("HiberFileSizePercent", size);
                    if (size != "0") Write("HiberFileType", "2");
                    return (0, "");
                case [_, "/type", var type]:
                    Write("HiberFileType", type == "reduced" ? "1" : "2");
                    return (0, "");
                default:
                    return (1, "Invalid parameters");
            }
        }
        if (args.Contains("Set-DnsClientDohServerAddress"))
        {
            var server = System.Text.RegularExpressions.Regex.Match(args, "-ServerAddress '([^']+)'").Groups[1].Value;
            fx.Network.Doh![server] = args.Contains("-AutoUpgrade $true");
            return (0, "");
        }
        return null;
    }
}
