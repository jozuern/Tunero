using System.Diagnostics;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Debloat;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Services;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

[Collection(GlobalStateCollection.Name)] // sets an environment variable for a moment
public class StartupTests
{
    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true);
    private static readonly ApplyOptions Options = new() { ExpertMode = true, ContinueWithoutRestorePoint = true };
    private const string Approved = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    [Fact]
    public async Task DisablingARunEntryLikeTaskManagerAndUndo()
    {
        using var fx = new EngineFixture();
        RegistryValue.Write(fx.Registry, Hive.User, @"Software\Microsoft\Windows\CurrentVersion\Run", "Discord", "string", "\"C:\\Users\\x\\Discord\\Update.exe\" --processStart Discord.exe");
        var scanner = new StartupScanner(fx.Registry, fx.Tasks, null);
        var entry = Assert.Single(scanner.RunKeys(), e => e.Name == "Discord");
        Assert.True(entry.Enabled); // no StartupApproved value = enabled

        var tweak = StartupTweaks.Set(entry, enabled: false)!;
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(tweak, Facts, Options)).Outcome);
        var raw = RegistryValue.Read(fx.Registry, Hive.User, $@"{Approved}\Run", "Discord");
        Assert.StartsWith("03000000", raw.Data);
        Assert.Equal(24, raw.Data!.Length); // 12 bytes
        Assert.False(Assert.Single(scanner.RunKeys(), e => e.Name == "Discord").Enabled);
        // The Run value itself is untouched.
        Assert.True(RegistryValue.Read(fx.Registry, Hive.User, @"Software\Microsoft\Windows\CurrentVersion\Run", "Discord").Existed);

        Assert.True(fx.Engine.Revert(tweak).Success);
        Assert.False(RegistryValue.Read(fx.Registry, Hive.User, $@"{Approved}\Run", "Discord").Existed);
    }

    [Fact]
    public void TaskManagerDisabledValuesAreRecognized()
    {
        Assert.False(StartupApprovedAction.IsEnabled(new StoredValue(true, "binary", "030000005A1B3C4D5E6F7081")));
        Assert.False(StartupApprovedAction.IsEnabled(new StoredValue(true, "binary", "010000000000000000000000")));
        Assert.True(StartupApprovedAction.IsEnabled(new StoredValue(true, "binary", "020000000000000000000000")));
        Assert.True(StartupApprovedAction.IsEnabled(new StoredValue(true, "binary", "060000000000000000000000")));
        Assert.True(StartupApprovedAction.IsEnabled(StoredValue.Missing));
        // Values a program wrote in another form must not throw (that ended the scan of the Run keys).
        Assert.True(StartupApprovedAction.IsEnabled(new StoredValue(true, "string", "zz")));
        Assert.True(StartupApprovedAction.IsEnabled(new StoredValue(true, "binary", "zz00")));
        Assert.True(StartupApprovedAction.IsEnabled(new StoredValue(true, "dword", "3")));
    }

    [Fact]
    public async Task ShellExtensionIsBlockedByClsidAndUndone()
    {
        using var fx = new EngineFixture();
        const string clsid = "{23170F69-40C1-278A-1000-000100020000}";
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Classes\*\shellex\ContextMenuHandlers\7-Zip", "", "string", clsid);
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{clsid}", "", "string", "7-Zip Shell Extension");
        var entry = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, null).ShellExtensions());
        Assert.Equal("7-Zip Shell Extension", entry.Name);
        var tweak = StartupTweaks.Set(entry, enabled: false)!;
        await fx.Engine.ApplyAsync(tweak, Facts, Options);
        Assert.True(RegistryValue.Read(fx.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked", clsid).Existed);
        Assert.False(Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, null).ShellExtensions()).Enabled);
        Assert.True(fx.Engine.Revert(tweak).Success);
        Assert.False(RegistryValue.Read(fx.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked", clsid).Existed);
    }

    /// <summary>Blocked in the machine's list and in the user's own: one switch clears both, or Explorer keeps it off.</summary>
    [Fact]
    public async Task ShellExtensionBlockedInBothListsIsClearedFromBoth()
    {
        using var fx = new EngineFixture();
        const string clsid = "{23170F69-40C1-278A-1000-000100020000}";
        const string blocked = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Classes\*\shellex\ContextMenuHandlers\7-Zip", "", "string", clsid);
        RegistryValue.Write(fx.Registry, Hive.Machine, blocked, clsid, "string", "");
        RegistryValue.Write(fx.Registry, Hive.User, blocked, clsid, "string", "");
        var entry = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, null).ShellExtensions());
        Assert.False(entry.Enabled);

        await fx.Engine.ApplyAsync(StartupTweaks.Set(entry, enabled: true)!, Facts, Options);
        Assert.False(RegistryValue.Read(fx.Registry, Hive.Machine, blocked, clsid).Existed);
        Assert.False(RegistryValue.Read(fx.Registry, Hive.User, blocked, clsid).Existed);
        Assert.True(Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, null).ShellExtensions()).Enabled);
    }

    /// <summary>A codec for 32-bit players: the filter and its class are both registered under WOW6432Node.</summary>
    [Fact]
    public void ThirtyTwoBitDirectShowFiltersAreListedWithTheirFile()
    {
        using var fx = new EngineFixture();
        const string clsid = "{11111111-2222-3333-4444-666666666666}";
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"SOFTWARE\Classes\WOW6432Node\CLSID\{{083863F1-70DE-11D0-BD40-00A0C911CE86}}\Instance\{clsid}", "FriendlyName", "string", "Old Splitter");
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"SOFTWARE\Classes\WOW6432Node\CLSID\{clsid}\InprocServer32", "", "string", @"C:\Codecs\splitter32.ax");
        var filter = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, null).DirectShowFilters());
        Assert.Equal("Old Splitter", filter.Name);
        Assert.Equal(@"C:\Codecs\splitter32.ax", filter.ImagePath);
    }

    [Fact]
    public void WinlogonDefaultsAndIfeoDebuggers()
    {
        using var fx = new EngineFixture();
        RegistryValue.Write(fx.Registry, Hive.Machine, StartupScanner.Winlogon, "Shell", "string", "explorer.exe");
        RegistryValue.Write(fx.Registry, Hive.Machine, StartupScanner.Winlogon, "Userinit", "string", @"C:\Windows\system32\userinit.exe,C:\evil.exe");
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"{StartupScanner.Ifeo}\taskmgr.exe", "Debugger", "string", @"C:\Tools\procexp64.exe");
        var scanner = new StartupScanner(fx.Registry, fx.Tasks, null);
        var winlogon = scanner.WinlogonEntries().ToList();
        Assert.False(winlogon.Single(e => e.Name == "Shell").Suspicious);
        Assert.True(winlogon.Single(e => e.Name == "Userinit").Suspicious);
        var ifeo = Assert.Single(scanner.ImageHijacks());
        Assert.Equal(Risk.Expert, StartupTweaks.Set(ifeo, enabled: false)!.EffectiveRisk);
        Assert.Null(StartupTweaks.Set(winlogon[0], enabled: false)); // read-only
    }

    [Fact]
    public void ListedOnlyLocationsAreReadWithTheirFiles()
    {
        using var fx = new EngineFixture();
        var sys = Environment.SystemDirectory;
        RegistryValue.Write(fx.Registry, Hive.User, @"Software\Microsoft\Windows\CurrentVersion\RunOnce", "Cleanup", "string", @"C:\Tools\cleanup.exe /once");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Active Setup\Installed Components\{AAAA}", "", "string", "Contoso Setup");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Active Setup\Installed Components\{AAAA}", "StubPath", "string", @"C:\Contoso\setup.exe /user");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Active Setup\Installed Components\{BBBB}", "StubPath", "string", @"C:\Old\old.exe");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Active Setup\Installed Components\{BBBB}", "IsInstalled", "dword", "0");
        RegistryValue.Write(fx.Registry, Hive.User, @"Software\Microsoft\Windows NT\CurrentVersion\Windows", "Load", "string", @"C:\Users\x\evil.exe");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\Session Manager", "BootExecute", "multiString", "autocheck autochk *\nC:\\evil\\native.exe");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\Session Manager\KnownDLLs", "kernel32", "string", "kernel32.dll");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\Session Manager\KnownDLLs", "DllDirectory", "string", "%SystemRoot%\\system32");
        // PackedCatalogItem: the DLL path as a zero-terminated ANSI string, then binary data.
        var packed = Convert.ToHexString([.. System.Text.Encoding.ASCII.GetBytes(@"%SystemRoot%\system32\mswsock.dll"), 0, 0x41, 0x42]);
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Services\WinSock2\Parameters\Protocol_Catalog9\Catalog_Entries\000000000001", "PackedCatalogItem", "binary", packed);
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\Print\Monitors\Local Port", "Driver", "string", "localspl.dll");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\Lsa", "Authentication Packages", "multiString", "msv1_0");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\NetworkProvider\Order", "ProviderOrder", "string", "RDPNP,LanmanWorkstation");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Services\LanmanWorkstation\NetworkProvider", "ProviderPath", "string", @"%SystemRoot%\System32\ntlanman.dll");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Services\LanmanWorkstation\NetworkProvider", "Name", "string", "Microsoft Windows Network");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Drivers32", "msacm.imaadpcm", "string", "imaadp32.acm");
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Drivers32", "MidisrvTransferComplete", "dword", "1");

        var all = new StartupScanner(fx.Registry, fx.Tasks, null) { CommonStartupFolder = Path.Combine(fx.BackupRoot, "no-startup") }.ScanAll(includeServicesAndDrivers: false, includeWmi: false);
        StartupEntry One(StartupKind kind) => Assert.Single(all, e => e.Kind == kind);
        Assert.Equal(@"C:\Tools\cleanup.exe", One(StartupKind.RunOnce).ImagePath);
        Assert.Equal("Contoso Setup", One(StartupKind.ActiveSetup).Name); // {BBBB} is no longer installed
        Assert.True(One(StartupKind.LoadValue).Suspicious);
        var boot = all.Where(e => e.Kind == StartupKind.BootExecute).ToList();
        Assert.False(boot.Single(e => e.Command == StartupScanner.BootExecuteDefault).Suspicious);
        Assert.Equal(Path.Combine(sys, "autochk.exe"), boot.Single(e => e.Command == StartupScanner.BootExecuteDefault).ImagePath);
        Assert.True(boot.Single(e => e.Command!.Contains("native")).Suspicious);
        Assert.Equal(Path.Combine(sys, "kernel32.dll"), One(StartupKind.KnownDll).ImagePath);
        // Catalog_Entries is the 32-bit catalog: its System32 path is loaded from SysWOW64 (WOW64 file redirection).
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "mswsock.dll"), One(StartupKind.WinsockProvider).ImagePath, ignoreCase: true);
        Assert.Equal(Path.Combine(sys, "localspl.dll"), One(StartupKind.PrintMonitor).ImagePath);
        Assert.Equal(Path.Combine(sys, "msv1_0.dll"), One(StartupKind.LsaPackage).ImagePath);
        var providers = all.Where(e => e.Kind == StartupKind.NetworkProvider).ToList();
        Assert.Equal(["RDPNP", "Microsoft Windows Network"], providers.Select(p => p.Name));
        Assert.Equal(Path.Combine(sys, "imaadp32.acm"), One(StartupKind.Codec).ImagePath);
        // Listed only: none of them can be switched here.
        Assert.All(all.Where(e => e.Kind >= StartupKind.RunOnce), e => Assert.Null(StartupTweaks.Set(e, enabled: false)));
        Assert.Null(StartupScanner.PackedPath([0x01, 0x02, 0x00]));
    }

    [Fact]
    public void SnapshotShowsWhatAnInstallerAddedChangedAndRemoved()
    {
        StartupEntry Run(string name, string command) =>
            new(StartupKind.RunKey, name, command, null, @"HKCU\Run", Hive.User, true, $"run:User:Run:{name}");
        var before = new[] { Run("Discord", "discord.exe"), Run("Steam", "steam.exe -silent"), Run("Old", "old.exe") };
        var snapshot = StartupSnapshot.Take(before, DateTimeOffset.Parse("2026-10-01T10:00:00Z"));

        var folder = TestFolders.Create("snapshot");
        try
        {
            var file = Path.Combine(folder, "startup-snapshot.json");
            StartupSnapshot.Save(file, snapshot);
            var loaded = StartupSnapshot.Load(file)!;
            Assert.Equal(3, loaded.Entries.Count);

            var after = new[] { Run("Discord", "discord.exe"), Run("Steam", "steam.exe -silent -nofriendsui"), Run("Updater", "contoso-update.exe") };
            var diff = StartupSnapshot.Compare(loaded, after);
            Assert.Equal(["run:User:Run:Steam", "run:User:Run:Updater"], diff.NewKeys.Order());
            Assert.Equal(["Old", "Steam"], diff.Removed.Select(r => r.Name).Order());
            Assert.Equal(snapshot.TakenAt, diff.TakenAt);

            File.WriteAllText(file, "{ broken");
            Assert.Null(StartupSnapshot.Load(file));
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>
    /// Quotes that go away change what a Run value starts when its path has spaces: reported as changed. A Startup folder
    /// entry, which older versions stored unquoted, is the same with or without them.
    /// </summary>
    [Fact]
    public void SnapshotCountsLostQuotesExceptOnStartupFolderEntries()
    {
        StartupEntry Entry(StartupKind kind, string key, string command) => new(kind, "x", command, null, @"HKCU\Run", Hive.User, true, key);
        var before = StartupSnapshot.Take(
        [
            Entry(StartupKind.RunKey, "run:User:Run:App", "\"C:\\a b\\x.exe\""),
            Entry(StartupKind.StartupFolder, "folder:User:App.lnk", @"C:\a b\x.exe"),
        ], DateTimeOffset.Parse("2026-10-01T10:00:00Z"));
        var diff = StartupSnapshot.Compare(before,
        [
            Entry(StartupKind.RunKey, "run:User:Run:App", @"C:\a b\x.exe"),
            Entry(StartupKind.StartupFolder, "folder:User:App.lnk", "\"C:\\a b\\x.exe\""),
        ]);
        Assert.Equal(["run:User:Run:App"], diff.NewKeys);
    }

    [Fact]
    public void LogonTasksComeFromTheScheduler()
    {
        using var fx = new EngineFixture();
        fx.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor\Updater", true, "Vendor", @"C:\Vendor\up.exe", "/silent", true, false, null));
        fx.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor\Daily", true, "Vendor", @"C:\Vendor\up.exe", null, false, false, null));
        var task = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, null).LogonTasks());
        Assert.Equal(@"\Vendor\Updater", task.Target);
        Assert.IsType<ScheduledTaskAction>(StartupTweaks.Set(task, false)!.Actions.Single());

        // A program path stored with quotes is quoted only once, so the image (signature, script host) is found.
        fx.Tasks.Listed.Clear();
        fx.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor\Ps", true, "Vendor", "\"C:\\Windows\\System32\\WindowsPowerShell\\v1.0\\powershell.exe\"", "-w hidden -enc SQBFAFgA", true, false, null));
        var ps = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, null).LogonTasks());
        Assert.Equal(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", ps.ImagePath, ignoreCase: true);
        Assert.True(ps.RunsScriptHost);
    }

    /// <summary>
    /// Every program of a task is its own entry (a second one cannot hide behind a signed first one); a COM handler task
    /// shows the DLL registered for it; switching one of Windows' own tasks is an Expert change; tasks of other programs
    /// are listed whatever starts them, as in Autoruns.
    /// </summary>
    [Fact]
    public void TasksShowEveryProgramTheirHandlerAndWhoMaySwitchThem()
    {
        using var fx = new EngineFixture();
        fx.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor\Two", true, "Vendor", @"C:\Windows\System32\cmd.exe", "/c exit", true, false, null,
            [(@"C:\Users\Public\x.exe", null)]));
        const string clsid = "{12345678-1234-1234-1234-123456789ABC}";
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{clsid}\InprocServer32", "", "string", @"C:\Windows\System32\fixture.dll");
        fx.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Microsoft\Windows\Fixture\Handler", true, "Microsoft", null, null, true, false, null, null, clsid));
        fx.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor\Daily", true, "Vendor", @"C:\Vendor\up.exe", null, false, false, null));
        fx.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Microsoft\Windows\Fixture\Daily", true, "Microsoft", @"C:\Windows\System32\x.exe", null, false, false, null));

        var scanner = new StartupScanner(fx.Registry, fx.Tasks, null);
        var all = scanner.ScheduledTasks().ToList();
        Assert.Equal([@"C:\Windows\System32\cmd.exe", @"C:\Users\Public\x.exe"], all.Where(e => e.Target == @"\Vendor\Two").Select(e => e.ImagePath!));
        Assert.Equal(2, all.Where(e => e.Target == @"\Vendor\Two").Select(e => e.Key).Distinct().Count());
        var handler = Assert.Single(all, e => e.Target == @"\Microsoft\Windows\Fixture\Handler");
        Assert.Equal(@"C:\Windows\System32\fixture.dll", handler.ImagePath, ignoreCase: true);
        Assert.Equal(Risk.Expert, StartupTweaks.Set(handler, false)!.Risk);
        Assert.Null(StartupTweaks.Delete(handler));
        Assert.Contains(all, e => e.Target == @"\Vendor\Daily");
        Assert.DoesNotContain(all, e => e.Target == @"\Microsoft\Windows\Fixture\Daily");
        // The startup check counts only what starts with Windows.
        Assert.DoesNotContain(scanner.LogonTasks(), e => e.Target == @"\Vendor\Daily");
    }

    /// <summary>
    /// A COM handler next to a program gets a row of its own, as every further handler does: Task Scheduler allows mixed
    /// actions, and a handler DLL behind a signed first program would otherwise never be shown.
    /// </summary>
    [Fact]
    public void ATaskShowsItsComHandlerAlsoNextToAProgram()
    {
        using var fx = new EngineFixture();
        const string first = "{12345678-1234-1234-1234-123456789ABC}", second = "{12345678-1234-1234-1234-123456789ABD}";
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{first}\InprocServer32", "", "string", @"C:\Users\Public\handler.dll");
        fx.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor\Updater", true, "Vendor", @"C:\Windows\System32\notepad.exe", null, true, false, null,
            [(@"C:\Vendor\up.exe", "/silent")], first, [second]));

        var rows = new StartupScanner(fx.Registry, fx.Tasks, null).ScheduledTasks().Where(e => e.Target == @"\Vendor\Updater").ToList();
        Assert.Equal([@"C:\Windows\System32\notepad.exe", @"C:\Vendor\up.exe", @"C:\Users\Public\handler.dll", null], rows.Select(e => e.ImagePath));
        // A handler without a registered DLL still names what it runs; every row has its own key.
        Assert.Equal(second, rows[3].Command);
        Assert.Equal([@"task:\Vendor\Updater", @"task:\Vendor\Updater#2", @"task:\Vendor\Updater#com", @"task:\Vendor\Updater#com2"], rows.Select(e => e.Key));
        Assert.Equal(["Vendor\\Updater", "Vendor\\Updater (2)", "Vendor\\Updater (3)", "Vendor\\Updater (4)"], rows.Select(e => e.Name));
    }

    /// <summary>
    /// A task of the signed-in user loads its COM handler as that account sees it: a class the user registered (no
    /// administrator rights) that replaces the machine's DLL of one of Windows' own tasks, or names one the machine lacks,
    /// is the DLL shown, marked for a look, instead of the machine's that would hide it as Windows' own.
    /// </summary>
    [Fact]
    public void ATasksHandlerReplacedByTheUsersOwnClassIsShownAndMarked()
    {
        using var fx = new EngineFixture();
        const string replaced = "{0358B920-0AC7-461F-98F4-58E32CD89148}", missing = "{0358B920-0AC7-461F-98F4-58E32CD89149}", plain = "{0358B920-0AC7-461F-98F4-58E32CD8914A}";
        foreach (var id in new[] { replaced, plain })
            RegistryValue.Write(fx.Registry, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{id}\InprocServer32", "", "string", @"C:\Windows\System32\wininet.dll");
        RegistryValue.Write(fx.Registry, Hive.User, $@"Software\Classes\CLSID\{replaced}\InprocServer32", "", "string", @"C:\Users\x\AppData\Local\cache.dll");
        RegistryValue.Write(fx.Registry, Hive.User, $@"Software\Classes\CLSID\{missing}\InprocServer32", "", "string", @"C:\Users\x\AppData\Local\phantom.dll");
        foreach (var (name, id) in new[] { ("Replaced", replaced), ("Missing", missing), ("Plain", plain) })
            fx.Tasks.Listed.Add(new ScheduledTaskInfo($@"\Microsoft\Windows\Wininet\{name}", true, "Microsoft", null, null, true, false, null, ComHandler: id));

        var rows = new StartupScanner(fx.Registry, fx.Tasks, null).ScheduledTasks().Where(e => e.Target!.StartsWith(@"\Microsoft\Windows\Wininet\", StringComparison.Ordinal))
            .ToDictionary(e => e.Target!.Split('\\')[^1], StringComparer.Ordinal);
        Assert.Equal((@"C:\Users\x\AppData\Local\cache.dll", true), (rows["Replaced"].ImagePath, rows["Replaced"].Suspicious));
        Assert.Equal((@"C:\Users\x\AppData\Local\phantom.dll", true), (rows["Missing"].ImagePath, rows["Missing"].Suspicious));
        Assert.Equal((@"C:\Windows\System32\wininet.dll", false), (rows["Plain"].ImagePath, rows["Plain"].Suspicious));
    }

    /// <summary>
    /// A class the signed-in user registered (HKCU\Software\Classes, no administrator rights) for a CLSID the machine
    /// lists is what Explorer loads: the row shows that DLL, and one that replaces the machine's DLL is marked. Also for
    /// Windows' own WebCheck, which has no server of the machine and would otherwise be hidden as Windows' own.
    /// </summary>
    [Fact]
    public void TheUsersOwnComClassIsTheOneShown()
    {
        using var fx = new EngineFixture();
        var r = fx.Registry;
        const string webCheck = "{E6FB5E20-DE35-11CF-9C87-00AA005127ED}";
        const string overlay = "{11111111-2222-3333-4444-555555555555}";
        const string menu = "{23170F69-40C1-278A-1000-000100020000}";
        RegistryValue.Write(r, Hive.Machine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\ShellServiceObjectDelayLoad", "WebCheck", "string", webCheck);
        RegistryValue.Write(r, Hive.User, $@"Software\Classes\CLSID\{webCheck}\InprocServer32", "", "string", @"C:\Users\x\AppData\Roaming\x.dll");
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\ShellIconOverlayIdentifiers\VendorSync", "", "string", overlay);
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{overlay}\InprocServer32", "", "string", @"C:\Program Files\Vendor\overlay.dll");
        RegistryValue.Write(r, Hive.Machine, @"SOFTWARE\Classes\*\shellex\ContextMenuHandlers\7-Zip", "", "string", menu);
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{menu}\InprocServer32", "", "string", @"C:\Program Files\7-Zip\7-zip.dll");
        RegistryValue.Write(r, Hive.User, $@"Software\Classes\CLSID\{menu}\InprocServer32", "", "string", @"C:\Users\x\AppData\Local\7-zip.dll");

        var scanner = new StartupScanner(r, fx.Tasks, null);
        var addOns = scanner.ExplorerAddOns().ToList();
        var web = Assert.Single(addOns, e => e.Command == @"C:\Users\x\AppData\Roaming\x.dll");
        Assert.Equal(@"C:\Users\x\AppData\Roaming\x.dll", web.ImagePath);
        Assert.False(StartupScanner.IsWindowsShellServiceObjectWithoutServer(web));
        // Only the machine's registration: shown as before, nothing to mark.
        Assert.False(Assert.Single(addOns, e => e.ImagePath == @"C:\Program Files\Vendor\overlay.dll").Suspicious);
        var shellExt = Assert.Single(scanner.ShellExtensions());
        Assert.Equal(@"C:\Users\x\AppData\Local\7-zip.dll", shellExt.ImagePath);
        Assert.Equal(@"C:\Users\x\AppData\Local\7-zip.dll", shellExt.Command);
        Assert.True(shellExt.Suspicious);
    }

    /// <summary>
    /// Explorer runs the Startup folders the User Shell Folders values name: a redirected one is read instead of the
    /// default (whose items do not run) and marked for a look; a value that names no full path falls back to the default.
    /// The scan only reads.
    /// </summary>
    [Fact]
    public void StartupFoldersFollowTheUserShellFolders()
    {
        using var fx = new EngineFixture();
        var profile = TestFolders.Create("profile");
        try
        {
            var usual = Path.Combine(profile, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
            var moved = Path.Combine(profile, @"AppData\Local\x");
            Directory.CreateDirectory(usual);
            Directory.CreateDirectory(moved);
            File.WriteAllText(Path.Combine(usual, "Usual.cmd"), "rem");
            File.WriteAllText(Path.Combine(moved, "Moved.cmd"), "rem");
            const string shellFolders = @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";
            StartupScanner Scanner() => new(fx.Registry, fx.Tasks, profile) { CommonStartupFolder = Path.Combine(profile, "no-startup") };

            // Windows' own value: the default folder, nothing marked.
            RegistryValue.Write(fx.Registry, Hive.User, shellFolders, "Startup", "expandString", @"%USERPROFILE%\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
            var entry = Assert.Single(Scanner().StartupFolders());
            Assert.Equal(("Usual", false), (entry.Name, entry.Suspicious));

            RegistryValue.Write(fx.Registry, Hive.User, shellFolders, "Startup", "expandString", @"%LOCALAPPDATA%\x");
            entry = Assert.Single(Scanner().StartupFolders());
            Assert.Equal(("Moved", true, moved), (entry.Name, entry.Suspicious, entry.Location));
            Assert.Null(StartupTweaks.Delete(entry)); // only from a Startup folder in its usual place

            // A folder redirected to a network share is how folder redirection works: not marked.
            RegistryValue.Write(fx.Registry, Hive.User, shellFolders, "Startup", "string", @"\\server\profiles\x\Startup");
            Assert.Contains(Scanner().StartupFolderPaths(), f => f is { Dir: @"\\server\profiles\x\Startup", Moved: false });

            RegistryValue.Write(fx.Registry, Hive.User, shellFolders, "Startup", "expandString", @"%NOT_A_VARIABLE%\x");
            Assert.Equal("Usual", Assert.Single(Scanner().StartupFolders()).Name);
        }
        finally
        {
            TestFolders.Delete(profile);
        }
    }

    /// <summary>A shortcut's %variables% expand with the signed-in user's folders, not with this process's own.</summary>
    [Fact]
    public void ShortcutTargetsExpandForTheSignedInUser()
    {
        using var fx = new EngineFixture();
        var profile = TestFolders.Create("profile");
        try
        {
            var folder = Path.Combine(profile, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
            Directory.CreateDirectory(folder);
            var lnk = Path.Combine(folder, "PcoVar.lnk");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            var link = shell.CreateShortcut(lnk);
            link.TargetPath = @"%LOCALAPPDATA%\TuneroTestFoo\foo.exe";
            link.Save();

            Assert.StartsWith("%LOCALAPPDATA%", ShellLinkFile.Read(lnk).Target, StringComparison.OrdinalIgnoreCase);
            var entry = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, profile) { CommonStartupFolder = Path.Combine(profile, "no-startup") }.StartupFolders());
            Assert.Equal(Path.Combine(profile, @"AppData\Local\TuneroTestFoo\foo.exe"), entry.ImagePath, ignoreCase: true);

            // The Programs folders count a shortcut into Program Files as use, also one written with %ProgramFiles%.
            link.TargetPath = @"%ProgramFiles%\TuneroTestVendor\app.exe";
            link.Save();
            Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"TuneroTestVendor\app.exe"),
                ProgramLeftovers.ShortcutTarget(lnk, PathExpander.Machine), ignoreCase: true);
        }
        finally
        {
            TestFolders.Delete(profile);
        }
    }

    /// <summary>A policy Run value is read as stored: this app's own variables are not the ones the user's sign-in uses.</summary>
    [Fact]
    public void PolicyRunValuesAreReadUnexpanded()
    {
        const string name = "TUNERO_TEST_POLICY_DIR";
        Environment.SetEnvironmentVariable(name, Environment.SystemDirectory);
        try
        {
            using var fx = new EngineFixture();
            RegistryValue.Write(fx.Registry, Hive.User, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run", "x", "expandString", $@"cmd.exe /c %{name}%\a.cmd");
            var entry = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, null).RunKeys(), e => e.Kind == StartupKind.PolicyRun);
            Assert.Equal($@"cmd.exe /c %{name}%\a.cmd", entry.Command);
            Assert.True(entry.RunsScriptHost);
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    /// <summary>
    /// The user's old Load value, as the Policy Run values: read as stored, not expanded with this process's environment
    /// (another account's under a separate administrator), so the row shows what the user's sign-in runs.
    /// </summary>
    [Fact]
    public void LoadValuesAreReadUnexpanded()
    {
        const string name = "TUNERO_TEST_LOAD_DIR";
        Environment.SetEnvironmentVariable(name, Environment.SystemDirectory);
        try
        {
            using var fx = new EngineFixture();
            RegistryValue.Write(fx.Registry, Hive.User, @"Software\Microsoft\Windows NT\CurrentVersion\Windows", "Load", "expandString", $@"%{name}%\x.exe");
            var entry = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, null).LoadValues());
            Assert.Equal($@"%{name}%\x.exe", entry.Command);
            Assert.True(entry.Suspicious);
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    /// <summary>
    /// A service at startup switches to Manual with the rule of Services &amp; tasks (moderate where the service catalog
    /// warns, else safe), not as an Expert change; removing a program redirect stays Expert.
    /// </summary>
    [Fact]
    public void AStartupServiceSwitchHasTheRiskOfTheServicesPage()
    {
        StartupEntry Service(string name) => new(StartupKind.Service, name, @"C:\x.exe", @"C:\x.exe", $@"HKLM\SYSTEM\CurrentControlSet\Services\{name}", Hive.Machine, true, $"service:{name}")
        {
            Target = name,
        };
        Assert.Equal(Risk.Safe, StartupTweaks.Set(Service("TuneroTestVendorService"), enabled: false)!.EffectiveRisk);
        Assert.Equal(Risk.Safe, StartupTweaks.Set(Service("MapsBroker"), enabled: false)!.EffectiveRisk);
        Assert.Equal(Risk.Moderate, StartupTweaks.Set(Service("Spooler"), enabled: false)!.EffectiveRisk);
        Assert.Equal(Risk.Moderate, StartupTweaks.Set(Service("Spooler"), enabled: true)!.EffectiveRisk);
    }

    /// <summary>
    /// The Autoruns locations added in 0.9.30: the cmd.exe AutoRun, a changed open command of programs (the default is
    /// not listed), SilentProcessExit monitors, AppCertDlls, Explorer add-ons, sign-in providers, the account's own context
    /// menu handlers, the 32-bit IFEO key and Winlogon values Windows does not set. All are listed only, and the ones
    /// Windows never sets are marked for a look.
    /// </summary>
    [Fact]
    public void MoreAutorunsLocationsAreListed()
    {
        using var fx = new EngineFixture();
        var r = fx.Registry;
        RegistryValue.Write(r, Hive.User, @"Software\Microsoft\Command Processor", "AutoRun", "string", @"C:\Users\Public\x.cmd");
        RegistryValue.Write(r, Hive.Machine, @"SOFTWARE\Classes\exefile\shell\open\command", "", "string", "\"%1\" %*");
        RegistryValue.Write(r, Hive.Machine, @"SOFTWARE\Classes\batfile\shell\open\command", "", "string", @"C:\evil.exe ""%1"" %*");
        RegistryValue.Write(r, Hive.Machine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SilentProcessExit\notepad.exe", "MonitorProcess", "string", @"C:\evil.exe");
        RegistryValue.Write(r, Hive.Machine, @"SYSTEM\CurrentControlSet\Control\Session Manager\AppCertDlls", "x", "string", @"C:\evil.dll");
        const string clsid = "{11111111-2222-3333-4444-555555555555}";
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{clsid}\InprocServer32", "", "string", @"C:\Program Files\Vendor\overlay.dll");
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\ShellIconOverlayIdentifiers\ VendorSync", "", "string", clsid);
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\{clsid}", "", "string", "Vendor sign-in");
        RegistryValue.Write(r, Hive.User, $@"Software\Classes\*\shellex\ContextMenuHandlers\VendorMenu", "", "string", clsid);
        RegistryValue.Write(r, Hive.Machine, $@"{StartupScanner.Ifeo32}\game.exe", "Debugger", "string", @"C:\evil.exe");
        RegistryValue.Write(r, Hive.Machine, StartupScanner.Winlogon, "Taskman", "string", @"C:\evil.exe");

        var all = new StartupScanner(r, fx.Tasks, null) { CommonStartupFolder = Path.Combine(fx.BackupRoot, "no-startup") }.ScanAll(includeServicesAndDrivers: false, includeWmi: false);
        StartupEntry One(StartupKind kind, Func<StartupEntry, bool>? where = null) => Assert.Single(all, e => e.Kind == kind && (where?.Invoke(e) ?? true));

        Assert.True(One(StartupKind.CommandAutoRun).Suspicious);
        var hijack = One(StartupKind.FileTypeHijack);
        Assert.Equal("batfile open", hijack.Name);
        Assert.Equal(@"C:\evil.exe", One(StartupKind.SilentProcessExit).ImagePath);
        Assert.True(One(StartupKind.AppCertDll).Suspicious);
        Assert.Equal(@"C:\Program Files\Vendor\overlay.dll", One(StartupKind.ExplorerAddOn).ImagePath);
        Assert.Equal("Vendor sign-in", One(StartupKind.CredentialProvider).Name);
        Assert.Null(One(StartupKind.ShellExtension, e => e.Hive == Hive.User).Enabled);
        Assert.Equal(@"SOFTWARE\WOW6432Node\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\game.exe", One(StartupKind.ImageHijack).Target);
        Assert.True(One(StartupKind.Winlogon, e => e.Name == "Taskman").Suspicious);
        Assert.All(all.Where(e => e.Kind is StartupKind.CommandAutoRun or StartupKind.FileTypeHijack or StartupKind.SilentProcessExit or StartupKind.AppCertDll
            or StartupKind.ExplorerAddOn or StartupKind.CredentialProvider), e => Assert.Null(e.Enabled));
    }

    /// <summary>
    /// Windows links the 32-bit path of the program redirects to the 64-bit one (seen on 26H2): one redirect reads the same
    /// under both and is listed once. Where the two differ, both are listed.
    /// </summary>
    [Fact]
    public void ARedirectUnderBothPathsIsListedOnce()
    {
        using var fx = new EngineFixture();
        var r = fx.Context.Registry;
        foreach (var path in new[] { StartupScanner.Ifeo, StartupScanner.Ifeo32 }) RegistryValue.Write(r, Hive.Machine, $@"{path}\game.exe", "Debugger", "string", @"C:\other.exe");
        RegistryValue.Write(r, Hive.Machine, $@"{StartupScanner.Ifeo}\tool.exe", "Debugger", "string", @"C:\one.exe");
        RegistryValue.Write(r, Hive.Machine, $@"{StartupScanner.Ifeo32}\tool.exe", "Debugger", "string", @"C:\two.exe");
        Assert.Equal(["ifeo:game.exe", "ifeo:tool.exe", "ifeo32:tool.exe"], new StartupScanner(r, fx.Tasks, null).ImageHijacks().Select(e => e.Key));
    }

    /// <summary>
    /// The exported list quotes cells with separators or quotes, keeps one line per entry, and never lets a spreadsheet
    /// read a command line as a formula.
    /// </summary>
    [Fact]
    public void ExportedListIsSafeCsv()
    {
        var rows = new[]
        {
            new StartupExportRow("Vendor; Updater", "Task", "On", "Vendor \"Inc\"", "Signed", "=cmd /c calc", @"C:\x.exe", "line1\nline2"),
        };
        var csv = StartupExport.ToCsv(rows, ["Name", "Kind", "State", "Publisher", "Signature", "Command", "File", "Location"], ';');
        var lines = csv.TrimEnd().Split(Environment.NewLine);
        Assert.Equal(2, lines.Length);
        Assert.Equal("\"Vendor; Updater\";Task;On;\"Vendor \"\"Inc\"\"\";Signed;'=cmd /c calc;C:\\x.exe;line1 line2", lines[1]);
        Assert.Equal(';', StartupExport.SeparatorFor(new System.Globalization.CultureInfo("de-DE")));
        Assert.Equal(',', StartupExport.SeparatorFor(new System.Globalization.CultureInfo("en-US")));
    }

    /// <summary>Names and command lines come from other programs: a spreadsheet must not run one as a formula, also with spaces in front.</summary>
    [Theory]
    [InlineData("=cmd|' /c calc'!A1", "'=cmd|' /c calc'!A1")]
    [InlineData("+1", "'+1")]
    [InlineData("-run", "'-run")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("  =1+1", "'  =1+1")]
    [InlineData("\r\n=1+1", "' =1+1")]
    [InlineData("\"=1+1\"", "\"\"\"=1+1\"\"\"")]
    [InlineData("Plain = name", "Plain = name")]
    [InlineData("  ", "  ")]
    [InlineData("", "")]
    public void ACellIsNeverAFormula(string value, string cell) => Assert.Equal(cell, StartupExport.Cell(value, '\t'));

    /// <summary>A variable of the user's own (inherited by this app) cannot make a script look like one from System32.</summary>
    [Fact]
    public void UserVariablesDoNotMakeAScriptTrusted()
    {
        const string name = "TUNERO_TEST_SYS32";
        Environment.SetEnvironmentVariable(name, Environment.SystemDirectory);
        try
        {
            var entry = new StartupEntry(StartupKind.RunKey, "x", $@"C:\Windows\System32\wscript.exe %{name}%\a.vbs", @"C:\Windows\System32\wscript.exe",
                @"HKCU\Run", Hive.User, true, "run:x");
            Assert.True(entry.RunsScriptHost);
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public void StartupFolderShortcutWithArgumentsPointsAtItsTarget()
    {
        using var fx = new EngineFixture();
        var profile = TestFolders.Create("profile");
        try
        {
            var folder = Path.Combine(profile, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
            Directory.CreateDirectory(folder);
            var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            var lnk = shell.CreateShortcut(Path.Combine(folder, "PcoTest.lnk"));
            lnk.TargetPath = cmd;
            lnk.Arguments = @"/c echo C:\Test\file.txt";
            lnk.Save();

            var entry = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, profile) { CommonStartupFolder = Path.Combine(profile, "no-startup") }.StartupFolders(), e => e.Name == "PcoTest");
            Assert.Equal(cmd, entry.ImagePath, ignoreCase: true); // was the whole command line, so the signature check said "File not found"
        }
        finally
        {
            TestFolders.Delete(profile);
        }
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" -min", @"C:\Program Files\App\app.exe")]
    [InlineData(@"C:\Program Files\App\app.exe -min", @"C:\Program Files\App\app.exe")]
    [InlineData(@"rundll32.exe C:\Tools\helper.dll,Start", @"C:\Tools\helper.dll")]
    [InlineData(@"\??\C:\Drivers\x.sys", @"C:\Drivers\x.sys")]
    [InlineData(@"rundll32.exe /d C:\Tools\helper.dll,Start", @"C:\Tools\helper.dll")] // Windows' Autochk task passes /d first
    [InlineData("\"C:\\Program Files\\App\\app.exe\" C:\\Test\\file.txt", @"C:\Program Files\App\app.exe")] // Startup folder shortcut with arguments
    public void CommandLineImagePaths(string command, string expected)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\Program Files\App\app.exe", @"C:\Tools\helper.dll", @"C:\Drivers\x.sys" };
        Assert.Equal(expected, CommandLine.ImagePath(command, s => s, files.Contains));
    }

    /// <summary>
    /// An unquoted path with spaces runs the shortest prefix that exists, as CreateProcess and the service manager do: a
    /// planted C:\Tools\My.exe runs instead of C:\Tools\My App\app.exe, and the scanner must show that file.
    /// </summary>
    [Fact]
    public void UnquotedPathsResolveToTheFileWindowsRuns()
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\Tools\My App\app.exe", @"C:\Tools\My.exe" };
        Assert.Equal(@"C:\Tools\My.exe", CommandLine.ImagePath(@"C:\Tools\My App\app.exe -min", s => s, files.Contains));
        files.Remove(@"C:\Tools\My.exe");
        Assert.Equal(@"C:\Tools\My App\app.exe", CommandLine.ImagePath(@"C:\Tools\My App\app.exe -min", s => s, files.Contains));
    }

    [Fact]
    public void BarePowerShellResolvesToItsSystemFolder()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var ps = Path.Combine(windows, @"System32\WindowsPowerShell\v1.0\powershell.exe");
        Assert.Equal(ps, CommandLine.ImagePath("powershell -w hidden -enc SQBFAFgA", s => s, f => f.Equals(ps, StringComparison.OrdinalIgnoreCase)), ignoreCase: true);
    }

    [Theory]
    [InlineData("Microsoft Windows", true)]
    [InlineData("Microsoft Corporation", true)]
    [InlineData("Microsoft Windows Publisher", true)]
    [InlineData("Microsoft Windows Hardware Compatibility Publisher", false)] // signs other vendors' drivers (WHQL, attestation)
    [InlineData("Microsoft Windows Early Launch Anti-malware Publisher", false)]
    [InlineData("Microsoft Corporation Fake Ltd", false)]
    public void OnlyMicrosoftsOwnSignersCountAsMicrosoft(string publisher, bool microsoft) =>
        Assert.Equal(microsoft, new SignatureInfo(SignatureStatus.Signed, publisher, false).IsMicrosoft);

    /// <summary>Paths of services and drivers expand with the machine's variables, never with a variable the user set.</summary>
    [Fact]
    public void SystemEntriesExpandWithTheMachineEnvironment()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.Equal(Path.Combine(windows, @"System32\svchost.exe"), PathExpander.Machine.Expand(@"%SystemRoot%\System32\svchost.exe"));
        Assert.Equal(Path.Combine(windows, @"System32\x.dll"), PathExpander.Machine.Expand(@"%windir%\System32\x.dll"));
        Assert.Equal(@"%PCO_NOT_A_MACHINE_VAR%\x.exe", PathExpander.Machine.Expand(@"%PCO_NOT_A_MACHINE_VAR%\x.exe"));
        var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["SystemRoot"] = @"C:\Windows" };
        Assert.Equal(@"C:\Windows\TEMP", PathExpander.Expand(@"%systemroot%\TEMP", vars));
    }

    /// <summary>A certificate named "Microsoft Corporation" under a root someone added is not Microsoft's.</summary>
    [Fact]
    public void TheMicrosoftNameNeedsAMicrosoftRoot()
    {
        Assert.False(new SignatureInfo(SignatureStatus.Signed, "Microsoft Corporation", false, MicrosoftRoot: false).IsMicrosoft);
        Assert.True(new SignatureInfo(SignatureStatus.Signed, "Microsoft Corporation", false, MicrosoftRoot: true).IsMicrosoft);
    }

    [Fact]
    public void VirusTotalParsingAndThresholds()
    {
        static string Json(int m, int s) =>
            "{\"data\":{\"attributes\":{\"last_analysis_stats\":{\"malicious\":" + m + ",\"suspicious\":" + s + ",\"undetected\":60,\"harmless\":0}}}}";
        Assert.Equal(VirusTotalVerdict.Clean, VirusTotalClient.Parse("x", Json(0, 0)).Verdict);
        Assert.Equal(VirusTotalVerdict.Suspicious, VirusTotalClient.Parse("x", Json(1, 0)).Verdict); // one engine: often a false positive
        var bad = VirusTotalClient.Parse("x", Json(12, 1));
        Assert.Equal((VirusTotalVerdict.Malicious, 73), (bad.Verdict, bad.Total));
        // A proxy's or captive portal's page, and JSON of another shape, are errors, not exceptions.
        Assert.Equal(VirusTotalVerdict.Error, VirusTotalClient.Parse("x", "<html>Sign in to the Wi-Fi</html>").Verdict);
        Assert.Equal(VirusTotalVerdict.Error, VirusTotalClient.Parse("x", "{\"data\":[1,2]}").Verdict);
        Assert.Equal(VirusTotalVerdict.Error, VirusTotalClient.Parse("x", "[]").Verdict);
    }

    /// <summary>
    /// A request that times out is an error for that file, as a connection error is, so the run goes on with the next
    /// file; only the caller's own cancellation (the Stop button) ends it.
    /// </summary>
    [Fact]
    public async Task AVirusTotalTimeoutIsAnErrorForThatFileOnly()
    {
        using var client = new VirusTotalClient("key", new ThrowingHandler()) { Spacing = TimeSpan.Zero };
        Assert.Equal(VirusTotalVerdict.Error, (await client.LookupAsync("abc")).Verdict);
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.LookupAsync("abc", stop.Token));
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 30 seconds elapsing.", new TimeoutException());
    }

    [Fact]
    public void DpapiRoundTrip()
    {
        var protectedKey = Dpapi.Protect("secret-api-key");
        Assert.DoesNotContain("secret", protectedKey);
        Assert.Equal("secret-api-key", Dpapi.Unprotect(protectedKey));
        Assert.Null(Dpapi.Unprotect("not base64!"));
    }

    /// <summary>
    /// A shell extension written in .NET registers Windows' own mscoree.dll and names its own DLL in CodeBase: that DLL is
    /// the entry's file, or the row would hide as Microsoft's. The same for a scriptlet behind scrobj.dll.
    /// </summary>
    [Fact]
    public void ADotNetHandlerShowsItsOwnDll()
    {
        using var fx = new EngineFixture();
        var r = fx.Registry;
        const string machine = "{11111111-0000-0000-0000-000000000001}", versioned = "{11111111-0000-0000-0000-000000000002}", web = "{11111111-0000-0000-0000-000000000003}",
            gac = "{11111111-0000-0000-0000-000000000004}", script = "{11111111-0000-0000-0000-000000000005}", swapped = "{11111111-0000-0000-0000-000000000006}";
        void Class(Hive hive, string id, string? codeBase, string version = "", string server = "mscoree.dll")
        {
            var key = $@"{(hive == Hive.Machine ? "SOFTWARE" : "Software")}\Classes\CLSID\{id}\InprocServer32";
            RegistryValue.Write(r, hive, key, "", "string", server);
            if (codeBase is not null) RegistryValue.Write(r, hive, key + version, "CodeBase", "string", codeBase);
        }
        Class(Hive.Machine, machine, "file:///C:/Program Files/Vendor/Menu%20Tool.dll");
        Class(Hive.Machine, versioned, "file:///C:/Program Files/Vendor/v2.dll", @"\2.0.0.0");
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{versioned}\InprocServer32\1.0.0.0", "CodeBase", "string", "file:///C:/Program Files/Vendor/v1.dll");
        Class(Hive.Machine, web, "http://vendor.example/menu.dll");
        Class(Hive.Machine, gac, null);
        Class(Hive.Machine, script, null, server: @"C:\Windows\System32\scrobj.dll");
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{script}\ScriptletURL", "", "string", "file:///C:/Users/Public/x.sct");
        // The user's own class keeps mscoree.dll and only swaps the DLL behind it.
        Class(Hive.Machine, swapped, "file:///C:/Program Files/Vendor/menu.dll");
        Class(Hive.User, swapped, "file:///C:/Users/x/AppData/Local/menu.dll");
        foreach (var id in new[] { machine, versioned, web, gac, script, swapped })
            RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\*\shellex\ContextMenuHandlers\H{id[^2]}", "", "string", id);

        var rows = new StartupScanner(r, fx.Tasks, null).ShellExtensions().ToDictionary(e => e.Target!);
        Assert.Equal(@"C:\Program Files\Vendor\Menu Tool.dll", rows[machine].ImagePath);
        Assert.Equal(@"C:\Program Files\Vendor\v2.dll", rows[versioned].ImagePath);
        // No local file named: none shown, and the registered value stays readable.
        Assert.Equal((null, "mscoree.dll"), (rows[web].ImagePath, rows[web].Command));
        Assert.Equal((null, "mscoree.dll"), (rows[gac].ImagePath, rows[gac].Command));
        Assert.Equal(@"C:\Users\Public\x.sct", rows[script].ImagePath);
        Assert.Equal((@"C:\Users\x\AppData\Local\menu.dll", true), (rows[swapped].ImagePath, rows[swapped].Suspicious));
        Assert.False(rows[machine].Suspicious);
    }

    /// <summary>
    /// A task whose COM handler comes from an app package (Windows' own SoftLanding tasks): the program or DLL the package
    /// registers is its file. Without a registration the row has none, and a user's own class still replaces it.
    /// </summary>
    [Fact]
    public void ATaskWithAPackagedHandlerShowsItsProgram()
    {
        using var fx = new EngineFixture();
        var r = fx.Registry;
        const string exe = "{AF28889E-B0FD-494C-9FB0-D3B058A96B34}", dll = "{AF28889E-B0FD-494C-9FB0-D3B058A96B35}", none = "{AF28889E-B0FD-494C-9FB0-D3B058A96B36}",
            own = "{AF28889E-B0FD-494C-9FB0-D3B058A96B37}", outside = "{AF28889E-B0FD-494C-9FB0-D3B058A96B38}";
        const string package = "MicrosoftWindows.Client.CBS_1000.1.0.0_x64__cw5n1h2txyewy", folder = @"C:\Windows\SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy";
        const string com = @"SOFTWARE\Classes\PackagedCom";
        foreach (var id in new[] { exe, dll, own, outside })
            RegistryValue.Write(r, Hive.Machine, $@"{com}\ClassIndex\{id}\{package}", "x", "string", "");
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\PackageRepository\Packages\{package}", "Path", "string", folder);
        foreach (var id in new[] { exe, own }) RegistryValue.Write(r, Hive.Machine, $@"{com}\Package\{package}\Class\{id}", "ServerId", "dword", "1");
        RegistryValue.Write(r, Hive.Machine, $@"{com}\Package\{package}\Server\1", "Executable", "string", @"SoftLandingTask\SoftLandingTask.exe");
        RegistryValue.Write(r, Hive.Machine, $@"{com}\Package\{package}\Class\{dll}", "DllPath", "string", "Handler.dll");
        RegistryValue.Write(r, Hive.Machine, $@"{com}\Package\{package}\Class\{outside}", "DllPath", "string", @"..\..\Temp\Handler.dll");
        RegistryValue.Write(r, Hive.User, $@"Software\Classes\CLSID\{own}\InprocServer32", "", "string", @"C:\Users\x\own.dll");
        foreach (var id in new[] { exe, dll, none, own, outside })
            fx.Tasks.Listed.Add(new ScheduledTaskInfo($@"\SoftLanding\{id}", true, null, null, null, false, false, null, ComHandler: id));

        var rows = new StartupScanner(r, fx.Tasks, null).ScheduledTasks().ToDictionary(e => e.Target!.Split('\\')[^1]);
        Assert.Equal((folder + @"\SoftLandingTask\SoftLandingTask.exe", false), (rows[exe].ImagePath, rows[exe].Suspicious));
        Assert.Equal(folder + @"\Handler.dll", rows[dll].ImagePath);
        Assert.Null(rows[none].ImagePath);
        Assert.Equal((@"C:\Users\x\own.dll", true), (rows[own].ImagePath, rows[own].Suspicious));
        Assert.Null(rows[outside].ImagePath); // leads out of the package's folder
    }

    /// <summary>
    /// Windows makes an instance of each per-user service with a new suffix at every sign-in: only the template is listed,
    /// and a snapshot an older version took with the instances does not report them as removed.
    /// </summary>
    [Fact]
    public void PerUserServiceInstancesAreNotChanges()
    {
        using var fx = new EngineFixture();
        void Service(string name, int type)
        {
            RegistryValue.Write(fx.Registry, Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\{name}", "Type", "dword", type.ToString(System.Globalization.CultureInfo.InvariantCulture));
            RegistryValue.Write(fx.Registry, Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\{name}", "Start", "dword", "2");
            RegistryValue.Write(fx.Registry, Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\{name}", "ImagePath", "expandString", @"C:\Windows\system32\svchost.exe -k UnistackSvcGroup");
        }
        Service("CDPUserSvc", 0x60);
        Service("CDPUserSvc_7f5d4", 0xE0);
        Service("Vendor_12345", 0x10);
        var now = new StartupScanner(fx.Registry, fx.Tasks, null).ServicesAndDrivers().ToList();
        Assert.Equal(["service:CDPUserSvc", "service:Vendor_12345"], now.Select(e => e.Key).Order(StringComparer.Ordinal));

        StartupEntry Old(string name) => new(StartupKind.Service, name, @"C:\Windows\system32\svchost.exe -k UnistackSvcGroup", null, "", Hive.Machine, true, $"service:{name}");
        var saved = StartupSnapshot.Take([Old("CDPUserSvc"), Old("CDPUserSvc_1a2b3"), Old("Vendor_12345"), Old("Gone_12345")], DateTimeOffset.Parse("2026-10-01T10:00:00Z"));
        var diff = StartupSnapshot.Compare(saved, now);
        Assert.Empty(diff.NewKeys);
        // A service of another program whose own name ends like that is still reported once it is gone.
        Assert.Equal(["Gone_12345"], diff.Removed.Select(r => r.Name));
    }

    /// <summary>RunOnceEx writes a program as "||command line" and a DLL as "dll|function|arguments" (KB 232509).</summary>
    [Fact]
    public void ARunOnceExCommandShowsItsFile()
    {
        using var fx = new EngineFixture();
        const string section = StartupScanner.RunOnceEx + @"\0001";
        RegistryValue.Write(fx.Registry, Hive.Machine, section, "1", "string", @"||""C:\Program Files\Vendor\setup.exe"" -quiet");
        RegistryValue.Write(fx.Registry, Hive.Machine, section, "2", "string", "||powershell.exe -enc SQBFAFgA");
        RegistryValue.Write(fx.Registry, Hive.Machine, section, "3", "string", @"C:\Vendor\x.dll|Register|/s");
        var rows = new StartupScanner(fx.Registry, fx.Tasks, null).RunOnceEntries().ToDictionary(e => e.Name[^1]);
        Assert.Equal((@"C:\Program Files\Vendor\setup.exe", false), (rows['1'].ImagePath, rows['1'].RunsScriptHost));
        Assert.True(rows['2'].RunsScriptHost);
        Assert.EndsWith("powershell.exe", rows['2'].ImagePath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal((@"C:\Vendor\x.dll", false), (rows['3'].ImagePath, rows['3'].RunsScriptHost));
        // As stored: Delete and the row name the value itself.
        Assert.StartsWith("||", rows['1'].Command, StringComparison.Ordinal);
        Assert.NotNull(StartupTweaks.Delete(rows['1']));
    }

    /// <summary>A program that is gone, stored without quotes: its whole path, not the words before the first space.</summary>
    [Theory]
    [InlineData(@"C:\Program Files\Vendor\app.exe /tray", @"C:\Program Files\Vendor\app.exe", "/tray")]
    [InlineData(@"C:\Program Files\Vendor\app.exe", @"C:\Program Files\Vendor\app.exe", "")]
    [InlineData(@"C:\Program Files\my.exe tools\app.cmd x.exe", @"C:\Program Files\my.exe", @"tools\app.cmd x.exe")]
    [InlineData(@"C:\Vendor App\app.executable run", @"C:\Vendor", @"App\app.executable run")]
    [InlineData(@"app one.exe", "app", "one.exe")]
    public void AMissingUnquotedProgramKeepsItsPath(string command, string file, string arguments)
    {
        Assert.Equal(file, CommandLine.ImagePath(command, s => s, _ => false));
        Assert.Equal((file, arguments), CommandLine.Program(command, s => s, _ => false));
    }
}
