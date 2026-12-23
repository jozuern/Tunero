using Optimizer.Core.Actions;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>Autoruns-style Delete for Startup folder files and tasks of other programs: backed up first, put back on undo.</summary>
public class StartupDeleteTests
{
    private static string TaskXml(string principal, string command = @"C:\Vendor\updater.exe", string? args = "/silent") => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <Principals><Principal id="Author">{principal}</Principal></Principals>
          <Actions Context="Author"><Exec><Command>{command}</Command>{(args is null ? "" : $"<Arguments>{args}</Arguments>")}</Exec></Actions>
        </Task>
        """;

    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true);
    private static readonly ApplyOptions Options = new() { ContinueWithoutRestorePoint = true };

    [Fact]
    public void TaskPrincipalSaysHowItCanBeRegisteredAgain()
    {
        Assert.Equal((3, "S-1-5-21-1-2-3-1001"), ScheduledTaskXml.Principal(TaskXml("<UserId>S-1-5-21-1-2-3-1001</UserId><LogonType>InteractiveToken</LogonType>")));
        Assert.Equal((2, "S-1-5-21-1-2-3-1001"), ScheduledTaskXml.Principal(TaskXml("<UserId>S-1-5-21-1-2-3-1001</UserId><LogonType>S4U</LogonType>")));
        Assert.Equal((5, "S-1-5-18"), ScheduledTaskXml.Principal(TaskXml("<UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel>")));
        Assert.Equal((4, "S-1-5-32-545"), ScheduledTaskXml.Principal(TaskXml("<GroupId>S-1-5-32-545</GroupId>")));
        // A stored password cannot be exported, so such a task could not come back: never deleted.
        Assert.Null(ScheduledTaskXml.Principal(TaskXml("<UserId>PC\\admin</UserId><LogonType>Password</LogonType>")));
        Assert.Null(ScheduledTaskXml.Principal(TaskXml("<UserId>PC\\admin</UserId><LogonType>InteractiveTokenOrPassword</LogonType>")));
        Assert.Null(ScheduledTaskXml.Principal("not xml"));
        Assert.Equal("\"C:\\Vendor\\updater.exe\" /silent", ScheduledTaskXml.Command(TaskXml("<UserId>S-1-5-18</UserId>")));
        // As the Startup page shows it: a program stored with quotes is quoted once, and one without arguments too.
        Assert.Equal("\"C:\\Program Files\\Vendor\\updater.exe\" --wake",
            ScheduledTaskXml.Command(TaskXml("<UserId>S-1-5-18</UserId>", "\"C:\\Program Files\\Vendor\\updater.exe\"", "--wake")));
        Assert.Equal("\"C:\\Vendor\\updater.exe\"", ScheduledTaskXml.Command(TaskXml("<UserId>S-1-5-18</UserId>", args: null)));
    }

    [Fact]
    public async Task DeletedTaskIsRegisteredAgainOnUndo()
    {
        using var fx = new EngineFixture();
        const string path = @"\Vendor\Updater";
        var xml = TaskXml("<UserId>S-1-5-18</UserId>");
        fx.Tasks.Xml[path] = xml;
        var entry = new StartupEntry(StartupKind.LogonTask, @"Vendor\Updater", @"""C:\Vendor\updater.exe"" /silent", @"C:\Vendor\updater.exe", @"Task Scheduler\Vendor", Hive.Machine, true, "task:vendor")
        {
            Target = path,
        };
        var delete = StartupTweaks.Delete(entry)!;
        Assert.IsType<ScheduledTaskDeleteAction>(Assert.Single(delete.Actions));
        // The confirmation shows what the task runs, not its XML.
        var line = Assert.Single(fx.Engine.Preview(delete));
        Assert.Equal("\"C:\\Vendor\\updater.exe\" /silent", line.Before);

        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(delete, Facts, Options)).Outcome);
        Assert.False(fx.Tasks.Xml.ContainsKey(path));

        // After a restart of the app the stored definition still undoes it, with the exported XML.
        var engine = new TweakEngine(fx.Context, new Backup.BackupStore(fx.BackupRoot, secure: false), fx.RestorePoints, "test", 26300);
        Assert.True(engine.Revert(engine.Resolve(delete.Id)!).Success);
        Assert.Equal(xml, fx.Tasks.Xml[path]);

        // A task with a stored password is not offered for a delete that could not be undone.
        fx.Tasks.Xml[path] = TaskXml("<UserId>PC\\admin</UserId><LogonType>Password</LogonType>");
        Assert.NotEqual(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(StartupTweaks.Delete(entry)!, Facts, Options)).Outcome);
        Assert.True(fx.Tasks.Xml.ContainsKey(path));
    }

    /// <summary>
    /// A deleted task its program registered again (a new version, a new path) is not "reset by Windows": nothing deletes
    /// it on its own, and deleting it again keeps the new XML, so undo brings back the program's current task.
    /// </summary>
    [Fact]
    public async Task ATaskPutBackByItsProgramIsNotDriftAndItsNewXmlIsKept()
    {
        using var fx = new EngineFixture();
        const string path = @"\Vendor\Updater";
        fx.Tasks.Xml[path] = TaskXml("<UserId>S-1-5-18</UserId>");
        var entry = new StartupEntry(StartupKind.LogonTask, @"Vendor\Updater", null, null, @"Task Scheduler\Vendor", Hive.Machine, true, "task:vendor") { Target = path };
        var delete = StartupTweaks.Delete(entry)!;
        await fx.Engine.ApplyAsync(delete, Facts, Options);

        var v2 = TaskXml("<UserId>S-1-5-18</UserId>", @"C:\Vendor\v2\updater.exe");
        fx.Tasks.Xml[path] = v2;
        Assert.Empty(fx.Engine.CheckDrift(Facts));

        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(delete, Facts, Options)).Outcome);
        Assert.True(fx.Engine.Revert(delete).Success);
        Assert.Equal(v2, fx.Tasks.Xml[path]);
    }

    /// <summary>The undo confirmation and the change log name the file's size and the task's program, never the stored bytes or XML.</summary>
    [Fact]
    public void StoredFilesAndTasksDisplayShort()
    {
        Assert.Equal("@file:8", new StoredValue(true, "file", Convert.ToBase64String(new byte[8])).Display);
        Assert.Equal("@file:7", new StoredValue(true, "file", Convert.ToBase64String(new byte[7])).Display);
        Assert.Equal("file of 1,400 bytes", Docs.Labels.Current.Display("en", "@file:1400"));
        Assert.Equal("Datei mit 1.400 Byte", Docs.Labels.Current.Display("de", "@file:1400"));
        Assert.Equal("\"C:\\Vendor\\updater.exe\" /silent", new StoredValue(true, "taskXml", TaskXml("<UserId>S-1-5-18</UserId>")).Display);
        Assert.Equal("@task", new StoredValue(true, "taskXml", "not xml").Display);
    }

    [Fact]
    public async Task DeletedStartupFileIsWrittenBackOnUndo()
    {
        using var fx = new EngineFixture();
        var profile = TestFolders.Create("profile");
        try
        {
            var folder = Path.Combine(profile, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "Helper.lnk");
            byte[] bytes = [0x4C, 0, 0, 0, 1, 2, 3, 250];
            await File.WriteAllBytesAsync(file, bytes);

            var entry = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, profile) { CommonStartupFolder = Path.Combine(profile, "no-startup") }.StartupFolders());
            var delete = StartupTweaks.Delete(entry)!;
            Assert.Equal(file, Assert.IsType<StartupFileDeleteAction>(Assert.Single(delete.Actions)).Path, ignoreCase: true);
            Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(delete, Facts, Options)).Outcome);
            Assert.False(File.Exists(file));

            var engine = new TweakEngine(fx.Context, new Backup.BackupStore(fx.BackupRoot, secure: false), fx.RestorePoints, "test", 26300);
            Assert.True(engine.Revert(engine.Resolve(delete.Id)!).Success);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(file));
        }
        finally
        {
            TestFolders.Delete(profile);
        }
    }

    /// <summary>
    /// A SilentProcessExit monitor is one key per program. Delete removes the whole key and undo writes it back with every
    /// value and its type, also after a restart of the app.
    /// </summary>
    [Fact]
    public async Task ADeletedExitMonitorComesBackWholeOnUndo()
    {
        using var fx = new EngineFixture();
        const string key = StartupScanner.SilentProcessExit + @"\notepad.exe";
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "MonitorProcess", "string", @"C:\Tools\watch.exe %e");
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "ReportingMode", "dword", "1");
        RegistryValue.Write(fx.Registry, Hive.Machine, StartupScanner.SilentProcessExit + @"\other.exe", "MonitorProcess", "string", @"C:\Tools\other.exe");
        // The settings of every monitor are values of the parent key: they stay.
        RegistryValue.Write(fx.Registry, Hive.Machine, StartupScanner.SilentProcessExit, "MaxNumberOfDumpFiles", "dword", "5");

        var entry = new StartupScanner(fx.Registry, fx.Tasks, null).SilentProcessExits().Single(e => e.Name == "notepad.exe");
        var delete = StartupTweaks.Delete(entry)!;
        Assert.Equal(key, Assert.IsType<RegistryKeyAction>(Assert.Single(delete.Actions)).Path);
        Assert.Equal(Risk.Moderate, delete.Risk);
        Assert.True(StartupTweaks.IsDelete(delete));
        // The confirmation counts what the key holds instead of showing its JSON.
        Assert.Equal("@regkey:2:0", Assert.Single(fx.Engine.Preview(delete)).Before);

        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(delete, Facts, Options)).Outcome);
        Assert.Equal(["other.exe"], new StartupScanner(fx.Registry, fx.Tasks, null).SilentProcessExits().Select(e => e.Name));
        Assert.Equal("5", RegistryValue.Read(fx.Registry, Hive.Machine, StartupScanner.SilentProcessExit, "MaxNumberOfDumpFiles").Data);

        var engine = new TweakEngine(fx.Context, new Backup.BackupStore(fx.BackupRoot, secure: false), fx.RestorePoints, "test", 26300);
        Assert.True(engine.Revert(engine.Resolve(delete.Id)!).Success);
        Assert.Equal(new StoredValue(true, "string", @"C:\Tools\watch.exe %e"), RegistryValue.Read(fx.Registry, Hive.Machine, key, "MonitorProcess"));
        Assert.Equal(new StoredValue(true, "dword", "1"), RegistryValue.Read(fx.Registry, Hive.Machine, key, "ReportingMode"));
    }

    /// <summary>Only a monitor's own key is deleted whole: not the key above it, a key below it or the key of another location.</summary>
    [Fact]
    public void OnlyAnExitMonitorsOwnKeyIsDeletedWhole()
    {
        StartupEntry Monitor(string location, Hive hive = Hive.Machine) =>
            new(StartupKind.SilentProcessExit, "x.exe", @"C:\Tools\watch.exe", @"C:\Tools\watch.exe", location, hive, null, "silentexit:x.exe");
        Assert.NotNull(StartupTweaks.Delete(Monitor($@"HKLM\{StartupScanner.SilentProcessExit}\x.exe")));
        Assert.Null(StartupTweaks.Delete(Monitor($@"HKLM\{StartupScanner.SilentProcessExit}")));
        Assert.Null(StartupTweaks.Delete(Monitor($@"HKLM\{StartupScanner.SilentProcessExit}\")));
        Assert.Null(StartupTweaks.Delete(Monitor($@"HKLM\{StartupScanner.SilentProcessExit}\x.exe\deeper")));
        Assert.Null(StartupTweaks.Delete(Monitor($@"HKLM\{StartupScanner.Ifeo}\x.exe")));
        Assert.Null(StartupTweaks.Delete(Monitor(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion")));
        Assert.Null(StartupTweaks.Delete(Monitor($@"HKCU\{StartupScanner.SilentProcessExit}\x.exe", Hive.User)));
        // The other locations that are listed only keep having no Delete.
        var listed = Monitor($@"HKLM\{StartupScanner.SilentProcessExit}\x.exe");
        foreach (var kind in new[] { StartupKind.ActiveSetup, StartupKind.CredentialProvider, StartupKind.PrintMonitor, StartupKind.LsaPackage, StartupKind.KnownDll, StartupKind.AppCertDll, StartupKind.ImageHijack })
            Assert.Null(StartupTweaks.Delete(listed with { Kind = kind }));
    }

    /// <summary>
    /// A RunOnceEx command is one value in a section's key. Delete removes that value only: the section's other commands
    /// and its title stay, and undo writes the value back, also after a restart of the app.
    /// </summary>
    [Fact]
    public async Task ARunOnceExCommandIsDeletedAloneAndComesBackOnUndo()
    {
        using var fx = new EngineFixture();
        const string section = StartupScanner.RunOnceEx + @"\001";
        RegistryValue.Write(fx.Registry, Hive.Machine, section, "", "string", "Finishing the setup");
        RegistryValue.Write(fx.Registry, Hive.Machine, section, "1", "string", @"C:\Setup\finish.exe /quiet");
        RegistryValue.Write(fx.Registry, Hive.Machine, section, "2", "string", @"C:\Setup\finish.dll|DllInstall");

        var entry = new StartupScanner(fx.Registry, fx.Tasks, null).RunOnceEntries().Single(e => e.Name == @"001\1");
        var delete = StartupTweaks.Delete(entry)!;
        var action = Assert.IsType<RegistryAction>(Assert.Single(delete.Actions));
        Assert.Equal((Hive.Machine, section, "1", true), (action.Hive, action.Path, action.Name, action.Delete));
        Assert.Equal(Risk.Safe, delete.Risk);
        Assert.False(delete.SignOut);
        Assert.True(StartupTweaks.IsDelete(delete));

        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(delete, Facts, Options)).Outcome);
        Assert.Equal([@"001\2"], new StartupScanner(fx.Registry, fx.Tasks, null).RunOnceEntries().Select(e => e.Name));
        Assert.Equal("Finishing the setup", RegistryValue.Read(fx.Registry, Hive.Machine, section, "").Data);

        var engine = new TweakEngine(fx.Context, new Backup.BackupStore(fx.BackupRoot, secure: false), fx.RestorePoints, "test", 26300);
        Assert.True(engine.Revert(engine.Resolve(delete.Id)!).Success);
        Assert.Equal(new StoredValue(true, "string", @"C:\Setup\finish.exe /quiet"), RegistryValue.Read(fx.Registry, Hive.Machine, section, "1"));
    }

    /// <summary>Only a value of a section directly below RunOnceEx: not a value of RunOnceEx itself, of a key below a section or of another key.</summary>
    [Fact]
    public void OnlyACommandOfARunOnceExSectionIsDeleted()
    {
        StartupEntry Command(string location, string name = @"001\1", Hive hive = Hive.Machine) =>
            new(StartupKind.RunOnce, name, @"C:\Setup\finish.exe", @"C:\Setup\finish.exe", location, hive, null, "runonceex:001:1");
        Assert.NotNull(StartupTweaks.Delete(Command($@"HKLM\{StartupScanner.RunOnceEx}\001")));
        // A value name may hold a backslash; a key name cannot.
        var nested = Assert.IsType<RegistryAction>(Assert.Single(StartupTweaks.Delete(Command($@"HKLM\{StartupScanner.RunOnceEx}\001", @"001\a\b"))!.Actions));
        Assert.Equal(@"a\b", nested.Name);
        Assert.Null(StartupTweaks.Delete(Command($@"HKLM\{StartupScanner.RunOnceEx}")));
        Assert.Null(StartupTweaks.Delete(Command($@"HKLM\{StartupScanner.RunOnceEx}\001\Depend")));
        Assert.Null(StartupTweaks.Delete(Command(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run")));
        Assert.Null(StartupTweaks.Delete(Command($@"HKCU\{StartupScanner.RunOnceEx}\001", hive: Hive.User)));
        // The name has to be a value of that section.
        Assert.Null(StartupTweaks.Delete(Command($@"HKLM\{StartupScanner.RunOnceEx}\001", @"002\1")));
        Assert.Null(StartupTweaks.Delete(Command($@"HKLM\{StartupScanner.RunOnceEx}\001", @"001\")));
        Assert.Null(StartupTweaks.Delete(Command($@"HKLM\{StartupScanner.RunOnceEx}\001", "1")));
    }

    private const string Overlays = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\ShellIconOverlayIdentifiers";
    private const string Overlays32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\ShellIconOverlayIdentifiers";
    private const string CopyHooks = @"SOFTWARE\Classes\Directory\shellex\CopyHookHandlers";

    /// <summary>
    /// An icon overlay handler is a key named for it. Delete removes that key whole, also when its name starts with
    /// spaces (the page shows the name trimmed), and undo writes it back. The COM class the key names is left alone.
    /// </summary>
    [Fact]
    public async Task AnIconOverlayHandlerIsDeletedWholeAndComesBackOnUndo()
    {
        using var fx = new EngineFixture();
        var r = fx.Registry;
        const string vendor = "{11111111-2222-3333-4444-555555555555}";
        const string other = "{66666666-7777-8888-9999-AAAAAAAAAAAA}";
        RegistryValue.Write(r, Hive.Machine, $@"{Overlays}\  VendorSync", "", "string", vendor);
        RegistryValue.Write(r, Hive.Machine, $@"{Overlays}\OtherSync", "", "string", other);
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{vendor}\InprocServer32", "", "string", @"C:\Program Files\Vendor\overlay.dll");
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{other}\InprocServer32", "", "string", @"C:\Program Files\Other\overlay.dll");

        var entry = new StartupScanner(r, fx.Tasks, null).ExplorerAddOns().Single(e => e.Name == "Icon overlay: VendorSync");
        var delete = StartupTweaks.Delete(entry)!;
        Assert.Equal($@"{Overlays}\  VendorSync", Assert.IsType<RegistryKeyAction>(Assert.Single(delete.Actions)).Path);
        Assert.Equal(Risk.Moderate, delete.Risk);
        // Explorer keeps a handler it has loaded until it starts again.
        Assert.True(delete.SignOut);
        Assert.Equal("@regkey:1:0", Assert.Single(fx.Engine.Preview(delete)).Before);

        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(delete, Facts, Options)).Outcome);
        Assert.Equal(["Icon overlay: OtherSync"], new StartupScanner(r, fx.Tasks, null).ExplorerAddOns().Select(e => e.Name));
        Assert.True(RegistryValue.Read(r, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{vendor}\InprocServer32", "").Existed);

        var engine = new TweakEngine(fx.Context, new Backup.BackupStore(fx.BackupRoot, secure: false), fx.RestorePoints, "test", 26300);
        Assert.True(engine.Revert(engine.Resolve(delete.Id)!).Success);
        Assert.Equal(new StoredValue(true, "string", vendor), RegistryValue.Read(r, Hive.Machine, $@"{Overlays}\  VendorSync", ""));
    }

    /// <summary>
    /// The same class in the 64-bit and the 32-bit list shows as one row at a time. Deleting the first and then the
    /// second are two changes with a backup each, so undo brings both keys back.
    /// </summary>
    [Fact]
    public async Task TheSameHandlerInBothListsIsTwoDeletions()
    {
        using var fx = new EngineFixture();
        var r = fx.Registry;
        const string vendor = "{11111111-2222-3333-4444-555555555555}";
        RegistryValue.Write(r, Hive.Machine, $@"{Overlays}\VendorSync", "", "string", vendor);
        RegistryValue.Write(r, Hive.Machine, $@"{Overlays32}\VendorSync", "", "string", vendor);
        StartupEntry Shown() => new StartupScanner(r, fx.Tasks, null).ExplorerAddOns().Single();

        var first = StartupTweaks.Delete(Shown())!;
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(first, Facts, Options)).Outcome);
        var second = StartupTweaks.Delete(Shown())!;
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal($@"{Overlays32}\VendorSync", Assert.IsType<RegistryKeyAction>(Assert.Single(second.Actions)).Path);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(second, Facts, Options)).Outcome);
        Assert.Empty(new StartupScanner(r, fx.Tasks, null).ExplorerAddOns());

        Assert.True(fx.Engine.Revert(first).Success);
        Assert.True(fx.Engine.Revert(second).Success);
        Assert.Equal(vendor, RegistryValue.Read(r, Hive.Machine, $@"{Overlays}\VendorSync", "").Data);
        Assert.Equal(vendor, RegistryValue.Read(r, Hive.Machine, $@"{Overlays32}\VendorSync", "").Data);
    }

    /// <summary>
    /// Only a handler's own key in a place Microsoft documents (icon overlays, copy hooks for folders), and never one
    /// whose file is in the Windows folder. The add-on lists that hold values stay listed only.
    /// </summary>
    [Fact]
    public void OnlyAHandlersOwnKeyOutsideWindowsIsDeleted()
    {
        StartupEntry AddOn(string place, string? key, string? file = @"C:\Program Files\Vendor\x.dll", Hive hive = Hive.Machine) =>
            new(StartupKind.ExplorerAddOn, "Icon overlay: x", file ?? "{11111111-2222-3333-4444-555555555555}", file, $@"HKLM\{place}", hive, null, "exploreraddon:x") { Target = key };
        Assert.NotNull(StartupTweaks.Delete(AddOn(Overlays, $@"{Overlays}\x")));
        Assert.NotNull(StartupTweaks.Delete(AddOn(Overlays32, $@"{Overlays32}\x")));
        Assert.NotNull(StartupTweaks.Delete(AddOn(CopyHooks, $@"{CopyHooks}\x")));
        // A handler whose file is gone is a leftover.
        Assert.NotNull(StartupTweaks.Delete(AddOn(Overlays, $@"{Overlays}\x", file: null)));

        // Windows' own handlers stay.
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.Null(StartupTweaks.Delete(AddOn(Overlays, $@"{Overlays}\Offline Files", Path.Combine(windows, "System32", "cscui.dll"))));
        Assert.Null(StartupTweaks.Delete(AddOn(CopyHooks, $@"{CopyHooks}\FileSystem", Path.Combine(windows.ToUpperInvariant(), "system32", "shell32.dll"))));

        // Not the list itself, nothing deeper, no key of another list, no other hive.
        Assert.Null(StartupTweaks.Delete(AddOn(Overlays, null)));
        Assert.Null(StartupTweaks.Delete(AddOn(Overlays, Overlays)));
        Assert.Null(StartupTweaks.Delete(AddOn(Overlays, $@"{Overlays}\")));
        Assert.Null(StartupTweaks.Delete(AddOn(Overlays, $@"{Overlays}\x\deeper")));
        Assert.Null(StartupTweaks.Delete(AddOn(Overlays, $@"{CopyHooks}\x")));
        Assert.Null(StartupTweaks.Delete(AddOn(Overlays, $@"{Overlays}\x", hive: Hive.User)));

        // The lists Microsoft does not document, and the ones that hold a value per add-on, are listed only.
        foreach (var place in new[]
                 {
                     @"SOFTWARE\Classes\Directory\Background\shellex\CopyHookHandlers",
                     @"SOFTWARE\Microsoft\Windows\CurrentVersion\ShellServiceObjectDelayLoad",
                     @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SharedTaskScheduler",
                 })
            Assert.Null(StartupTweaks.Delete(AddOn(place, $@"{place}\x")));
    }

    /// <summary>The scanner hands over a handler's key only where the key is the entry: the value lists get none.</summary>
    [Fact]
    public void OnlyHandlersThatAreKeysCarryTheirKey()
    {
        using var fx = new EngineFixture();
        var r = fx.Registry;
        const string hook = "{11111111-2222-3333-4444-555555555555}";
        const string service = "{66666666-7777-8888-9999-AAAAAAAAAAAA}";
        RegistryValue.Write(r, Hive.Machine, $@"{CopyHooks}\VendorHook", "", "string", hook);
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{hook}\InprocServer32", "", "string", @"C:\Program Files\Vendor\hook.dll");
        RegistryValue.Write(r, Hive.Machine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\ShellServiceObjectDelayLoad", "VendorService", "string", service);
        RegistryValue.Write(r, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{service}\InprocServer32", "", "string", @"C:\Program Files\Vendor\service.dll");

        var addOns = new StartupScanner(r, fx.Tasks, null).ExplorerAddOns().ToList();
        var copyHook = Assert.Single(addOns, e => e.Name == "Copy hook: VendorHook");
        Assert.Equal($@"{CopyHooks}\VendorHook", copyHook.Target);
        Assert.Equal($@"{CopyHooks}\VendorHook", Assert.IsType<RegistryKeyAction>(Assert.Single(StartupTweaks.Delete(copyHook)!.Actions)).Path);
        var delayLoad = Assert.Single(addOns, e => e.Name == "Shell service object: VendorService");
        Assert.Null(delayLoad.Target);
        Assert.Null(StartupTweaks.Delete(delayLoad));
    }

    [Fact]
    public void OnlyFilesDirectlyInAStartupFolder()
    {
        Assert.True(StartupFileDeleteAction.IsStartupFile(@"C:\Users\a\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\x.lnk"));
        Assert.True(StartupFileDeleteAction.IsStartupFile(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\StartUp\x.lnk"));
        Assert.False(StartupFileDeleteAction.IsStartupFile(@"C:\Windows\System32\drivers\etc\hosts"));
        Assert.False(StartupFileDeleteAction.IsStartupFile(@"C:\Users\a\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\..\..\x.lnk"));
        Assert.False(StartupFileDeleteAction.IsStartupFile(@"C:\Users\a\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\desktop.ini"));
        Assert.False(StartupFileDeleteAction.IsStartupFile(@"Startup\x.lnk"));
        // The action refuses such a path also when a backup was edited to name it.
        var action = new StartupFileDeleteAction { Path = @"C:\Windows\System32\drivers\etc\hosts" };
        Assert.Throws<InvalidOperationException>(() => action.Restore(null!, new StoredValue(true, "file", "AA==")));
    }

    /// <summary>
    /// A task a program registered without administrator rights belongs to the user, whose full access comes from being its
    /// creator. Undo registers it from the elevated app, so its permissions are saved with it, with that access written
    /// out: the program can still change its own task afterwards.
    /// </summary>
    [Fact]
    public async Task ADeletedTaskKeepsItsPermissions()
    {
        using var fx = new EngineFixture();
        const string path = @"\Vendor\Updater", user = "S-1-5-21-1-2-3-1001";
        var xml = TaskXml($"<UserId>{user}</UserId>");
        fx.Tasks.Xml[path] = xml;
        fx.Tasks.Security[path] = $"O:{user}G:{user}D:AI(A;ID;FR;;;BU)(A;ID;FA;;;BA)";
        var entry = new StartupEntry(StartupKind.LogonTask, @"Vendor\Updater", null, null, @"Task Scheduler\Vendor", Hive.Machine, true, "task:vendor") { Target = path };
        var delete = StartupTweaks.Delete(entry)!;
        await fx.Engine.ApplyAsync(delete, Facts, Options);
        Assert.True(fx.Engine.Revert(delete).Success);

        var sddl = ScheduledTaskXml.Security(fx.Tasks.Xml[path])!;
        var acl = new System.Security.AccessControl.RawSecurityDescriptor(sddl).DiscretionaryAcl!.Cast<System.Security.AccessControl.CommonAce>().ToList();
        const int full = 0x1F01FF;
        Assert.Contains(acl, a => a.SecurityIdentifier.Value == user && a.AccessMask == full);
        Assert.Contains(acl, a => a.SecurityIdentifier.Value == "S-1-5-32-544" && a.AccessMask == full);
        Assert.Contains(acl, a => a.SecurityIdentifier.Value == "S-1-5-32-545" && a.AccessMask != full);
        // Written out, not inherited: the folder's own entries do not decide what comes back.
        Assert.All(acl, a => Assert.False(a.IsInherited));
        Assert.Equal((3, user), ScheduledTaskXml.Principal(fx.Tasks.Xml[path]));
        Assert.Equal(ScheduledTaskXml.Command(xml), ScheduledTaskXml.Command(fx.Tasks.Xml[path]));

        // Registered again, a task reports its permissions in other words: it is still the same task.
        var stored = new StoredValue(true, "taskXml", fx.Tasks.Xml[path]);
        Assert.True(stored.SameAs(new StoredValue(true, "taskXml", xml)));
        Assert.False(stored.SameAs(new StoredValue(true, "taskXml", TaskXml($"<UserId>{user}</UserId>", @"C:\Vendor\v2.exe"))));
    }

    /// <summary>An overlay handler written in .NET has its own DLL behind Windows' mscoree.dll: it is not Windows' own and can go.</summary>
    [Fact]
    public void ADotNetIconOverlayCanBeDeleted()
    {
        using var fx = new EngineFixture();
        const string id = "{22222222-0000-0000-0000-000000000001}";
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"{Overlays}\Vendor", "", "string", id);
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{id}\InprocServer32", "", "string", @"C:\Windows\System32\mscoree.dll");
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{id}\InprocServer32", "CodeBase", "string", "file:///C:/Program Files/Vendor/overlay.dll");
        var entry = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, null).ExplorerAddOns());
        Assert.Equal(@"C:\Program Files\Vendor\overlay.dll", entry.ImagePath);
        Assert.NotNull(StartupTweaks.Delete(entry));
    }

    /// <summary>Read only: Task Scheduler gives the owner and permissions of a task in the form the backup keeps them.</summary>
    [Fact]
    [Trait("Category", "Hardware")]
    public void ATaskOnThisPcReportsItsPermissions()
    {
        var tasks = new Platform.SystemTaskScheduler();
        var path = tasks.List().Select(t => t.Path).First(p => tasks.ExportXml(p) is { } xml && ScheduledTaskXml.Security(xml) is null && tasks.SecurityDescriptor(p) is not null);
        var sddl = tasks.SecurityDescriptor(path)!;
        Assert.StartsWith("O:", sddl, StringComparison.Ordinal);
        Assert.StartsWith("D:", ScheduledTaskXml.Security(ScheduledTaskXml.WithSecurity(tasks.ExportXml(path)!, sddl)), StringComparison.Ordinal);
    }
}
