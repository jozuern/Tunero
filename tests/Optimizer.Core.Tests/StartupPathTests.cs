using System.Security.AccessControl;
using System.Security.Principal;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// How the Startup and Services pages read paths and names: a file path is not parsed as a command line, rundll32 entry
/// points are found in every form, driver package names are readable, and a service that a tweak changes is not also
/// changed on the Services page. Only temp folders and hand-made strings; nothing on this PC is changed.
/// </summary>
public sealed class StartupPathTests
{
    [Fact]
    public void AStartupFolderFileIsCheckedItselfNotAPlantedPrefix()
    {
        using var fx = new EngineFixture();
        var profile = TestFolders.Create("profile");
        try
        {
            // "Start Menu" has a space: read as an unquoted command line, ...\Windows\Start.exe would be the program.
            var windows = Path.Combine(profile, @"AppData\Roaming\Microsoft\Windows");
            var folder = Path.Combine(windows, @"Start Menu\Programs\Startup");
            Directory.CreateDirectory(folder);
            var evil = Path.Combine(folder, "evil.exe");
            File.WriteAllBytes(evil, [0x4D, 0x5A]);
            File.WriteAllBytes(Path.Combine(windows, "Start.exe"), [0x4D, 0x5A]);

            var entry = Assert.Single(new StartupScanner(fx.Registry, fx.Tasks, profile) { CommonStartupFolder = Path.Combine(profile, "no-startup") }.StartupFolders());
            Assert.Equal(evil, entry.ImagePath, ignoreCase: true);
            Assert.Equal($"\"{evil}\"", entry.Command);
        }
        finally
        {
            TestFolders.Delete(profile);
        }
    }

    [Fact]
    public void AnOlderSnapshotWithTheUnquotedPathDoesNotCallTheFileChanged()
    {
        const string Tool = @"C:\Users\x\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\tool.exe";
        var before = StartupSnapshot.Take([Folder(Tool)], DateTimeOffset.Parse("2026-10-01T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var diff = StartupSnapshot.Compare(before, [Folder($"\"{Tool}\"")]);
        Assert.Empty(diff.NewKeys);
        Assert.Empty(diff.Removed);
        // A changed command still counts.
        Assert.NotEmpty(StartupSnapshot.Compare(before, [Folder($"\"{Tool}\" -min")]).NewKeys);

        static StartupEntry Folder(string command) =>
            new(StartupKind.StartupFolder, "tool", command, null, @"C:\Startup", Hive.User, true, "folder:User:tool.exe");
    }

    [Theory]
    // An InprocServer32 value or a ServiceDll names one file: spaces are part of it, a planted Foo.exe is not checked.
    [InlineData(@"C:\Users\me\AppData\Local\Foo Bar\evil.dll", @"C:\Users\me\AppData\Local\Foo Bar\evil.dll")]
    [InlineData(@"""C:\Program Files\Vendor App\x.dll""", @"C:\Program Files\Vendor App\x.dll")]
    [InlineData(@"  C:\Program Files\Vendor App\x.dll ", @"C:\Program Files\Vendor App\x.dll")]
    [InlineData(@"\??\C:\Drivers\x.sys", @"C:\Drivers\x.sys")]
    public void AFileValueIsOneFile(string value, string expected)
    {
        // Every prefix exists, as a planted file would.
        Assert.Equal(expected, CommandLine.FilePath(value, s => s, _ => true));
        Assert.Null(CommandLine.FilePath("  ", s => s, _ => true));
    }

    [Fact]
    public void AFileValueExpandsVariablesAndFindsABareName()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.Equal(Path.Combine(windows, @"System32\x.dll"), CommandLine.FilePath(@"""%SystemRoot%\System32\x.dll""", s => s.Replace("%SystemRoot%", windows, StringComparison.OrdinalIgnoreCase)), ignoreCase: true);
        var system = Path.Combine(windows, "System32");
        Assert.Equal(Path.Combine(system, "x.dll"), CommandLine.FilePath("x.dll", s => s, f => f.Equals(Path.Combine(system, "x.dll"), StringComparison.OrdinalIgnoreCase)), ignoreCase: true);
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\shell32.dll,ShellExec_RunDLL x.exe", "ShellExec_RunDLL")]
    // Windows' own syntax: the DLL quoted, the entry point after the closing quote, also after a space.
    [InlineData(@"""C:\Windows\System32\shell32.dll"",ShellExec_RunDLL x.exe", "ShellExec_RunDLL")]
    [InlineData(@"""C:\Program Files\Windows Photo Viewer\PhotoViewer.dll"", ImageView_Fullscreen %1", "ImageView_Fullscreen")]
    [InlineData(@"url.dll, FileProtocolHandler evil.exe", "FileProtocolHandler")]
    [InlineData(@"/d C:\Tools\helper.dll,Start", "Start")]
    [InlineData(@"C:\Tools\helper.dll", null)]
    public void TheRundllEntryPointIsReadInEveryForm(string args, string? expected) =>
        Assert.Equal(expected, CommandLine.RundllEntryPoint(args));

    [Theory]
    [InlineData(@"rundll32.exe ""C:\Windows\System32\shell32.dll"",ShellExec_RunDLL C:\Windows\System32\cmd.exe /c powershell -w hidden -enc SQBFAFgA", true)]
    [InlineData(@"rundll32.exe url.dll, FileProtocolHandler C:\Windows\System32\notepad.exe", true)]
    [InlineData(@"rundll32.exe C:\Windows\System32\x.dll,Entry C:\Windows\System32\cmd.exe", true)]
    [InlineData(@"""C:\Windows\system32\rundll32.exe"" ""C:\Windows\System32\x.dll"", Entry", false)]
    public void ARundllProxyIsFoundWhenTheDllIsQuotedOrASpaceFollowsTheComma(string command, bool flagged)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.Equal(flagged, CommandLine.RunsUnverifiedScript(command.Replace(@"C:\Windows", windows, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// The Windows Script Host's own options (//B, //Nologo, //E:jscript) are switches, not paths: a trusted script
    /// started with them is trusted. A path with forward slashes still counts as a path.
    /// </summary>
    [Theory]
    [InlineData(@"C:\Windows\System32\wscript.exe //B //Nologo ""C:\Program Files\App\uninstall.vbs""", false)]
    [InlineData(@"cscript.exe //E:jscript //Nologo ""C:\Program Files\App\run.js""", false)]
    [InlineData(@"wscript.exe //B ""C:\Users\Public\x.vbs""", true)]
    [InlineData(@"wscript.exe //B //server/share/x.vbs", true)]
    [InlineData(@"wscript.exe //B //Nologo", true)]
    public void ScriptHostOptionsAreNotPaths(string command, bool flagged)
    {
        static bool AdminOnly(string f) => f.StartsWith(@"C:\Program Files", StringComparison.OrdinalIgnoreCase);
        Assert.Equal(flagged, CommandLine.RunsUntrustedCode(command, AdminOnly, s => s, _ => false));
    }

    /// <summary>
    /// Only PowerShell gets the rules for inline PowerShell code: Python, Perl and PHP also start with "p", but a "(" in
    /// their script's path or a -E switch is no PowerShell command.
    /// </summary>
    [Theory]
    [InlineData(@"""C:\Program Files (x86)\Python\python.exe"" ""C:\Program Files (x86)\Tool\uninstall.py""", false)]
    [InlineData(@"python.exe -E ""C:\Program Files\Tool\uninstall.py""", false)]
    [InlineData(@"perl.exe -I ""C:\Program Files\Tool\lib"" ""C:\Program Files\Tool\uninstall.pl""", false)]
    [InlineData(@"powershell.exe -E SQBFAFgA", true)]
    [InlineData(@"pwsh ""C:\Program Files (x86)\Tool\u.ps1""", true)]
    [InlineData(@"powershell.exe -File ""C:\Program Files (x86)\Tool\u.ps1""", false)]
    public void OnlyPowerShellGetsThePowerShellRules(string command, bool flagged)
    {
        static bool AdminOnly(string f) => f.StartsWith(@"C:\Program Files", StringComparison.OrdinalIgnoreCase);
        Assert.Equal(flagged, CommandLine.RunsUntrustedCode(command, AdminOnly, s => s, _ => false, interpreters: true));
    }

    [Theory]
    [InlineData("@oem19.inf,%ServiceDisplayName%;Intel(R) Innovation Platform Framework Service", "Intel(R) Innovation Platform Framework Service")]
    [InlineData("@oem79.inf,%SvcDesc.IBMPMSVC%;Lenovo PM Service", "Lenovo PM Service")]
    // The text after the key may hold a ';' itself.
    [InlineData("@x.inf,%Name%;Vendor; Helper", "Vendor; Helper")]
    [InlineData("@oem1.inf,%Name%", null)]
    [InlineData(@"@%SystemRoot%\system32\x.dll,-101", null)]
    public void ADriverPackageNameGivesItsText(string value, string? expected) =>
        Assert.Equal(expected, StartupScanner.InfFallback(value));

    [Fact]
    public void ResolvingAnInfNameGivesTheReadableName()
    {
        Assert.Equal("Logitech LampArray Service", StartupScanner.ResolveIndirect("@oem27.inf,%logi_lamparray_service.SvcName%;Logitech LampArray Service"));
        Assert.Equal("Plain name", StartupScanner.ResolveIndirect("Plain name"));
        // A resource string of Windows itself (the Recycle Bin's name) resolves to its text, in Windows' language.
        var windowsText = StartupScanner.ResolveIndirect(@"@%SystemRoot%\system32\shell32.dll,-8964");
        Assert.False(string.IsNullOrWhiteSpace(windowsText));
        Assert.False(windowsText!.StartsWith('@'));
        Assert.Equal("Microsoft IPv6 Protocol Driver", StartupScanner.ResolveIndirect("@pco-no-such-file.dll,-100;Microsoft IPv6 Protocol Driver"));
        Assert.Null(StartupScanner.ResolveIndirect(@"@%SystemRoot%\system32\drivers\pco-no-such-driver.sys,-200"));
    }

    /// <summary>
    /// UCPD.sys and other drivers of Windows name a text their file does not have: the Startup page then says what the file
    /// is, or the service's name, never "@%SystemRoot%\...,-200".
    /// </summary>
    [Fact]
    public void AnUnresolvableServiceNameGivesTheFilesDescription()
    {
        const string raw = @"@%SystemRoot%\system32\drivers\pco-no-such-driver.sys,-200";
        var file = typeof(StartupPathTests).Assembly.Location;
        var described = StartupScanner.FileDescription(file);
        Assert.False(string.IsNullOrEmpty(described));

        using var fx = new EngineFixture();
        void Driver(string name, string? display, string image)
        {
            var key = $@"SYSTEM\CurrentControlSet\Services\{name}";
            RegistryValue.Write(fx.Registry, Hive.Machine, key, "Start", "dword", "1");
            RegistryValue.Write(fx.Registry, Hive.Machine, key, "Type", "dword", "2");
            RegistryValue.Write(fx.Registry, Hive.Machine, key, "ImagePath", "expandString", image);
            if (display is not null) RegistryValue.Write(fx.Registry, Hive.Machine, key, "DisplayName", "string", display);
        }
        Driver("Described", raw, file);
        Driver("NoFile", raw, @"system32\drivers\pco-no-such-driver.sys");
        Driver("Named", "A driver", file);
        Driver("Unnamed", null, file);
        var names = new StartupScanner(fx.Registry, fx.Tasks, null).ServicesAndDrivers().ToDictionary(e => e.Target!, e => e.Name);
        Assert.Equal((described, "NoFile", "A driver", "Unnamed"), (names["Described"], names["NoFile"], names["Named"], names["Unnamed"]));
        // A service hosted by svchost.exe is not the "Host Process for Windows Services".
        Assert.Equal("WaaSMedicSvc", StartupScanner.ReadableName("@pco-no-such-file.dll,-100", Path.Combine(Environment.SystemDirectory, "svchost.exe"), "WaaSMedicSvc"));
    }

    /// <summary>Windows locks the keys of a few services even against administrators: the list goes on without them.</summary>
    [Fact]
    public void AServiceKeyThatCannotBeReadHidesNoOther()
    {
        const string services = @"SYSTEM\CurrentControlSet\Services";
        using var fx = new EngineFixture();
        foreach (var name in new[] { "Locked", "Open" })
        {
            RegistryValue.Write(fx.Registry, Hive.Machine, $@"{services}\{name}", "Start", "dword", "1");
            RegistryValue.Write(fx.Registry, Hive.Machine, $@"{services}\{name}", "Type", "dword", "1");
            RegistryValue.Write(fx.Registry, Hive.Machine, $@"{services}\{name}", "ImagePath", "expandString", @"system32\drivers\pco-no-such-driver.sys");
        }
        using var root = fx.Registry.Open(Hive.Machine, services, writable: true)!;
        using var locked = root.OpenSubKey("Locked", Microsoft.Win32.RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ReadPermissions | RegistryRights.ChangePermissions)!;
        var security = locked.GetAccessControl();
        var denied = new RegistryAccessRule(WindowsIdentity.GetCurrent().User!, RegistryRights.QueryValues, AccessControlType.Deny);
        security.AddAccessRule(denied);
        locked.SetAccessControl(security);
        try
        {
            Assert.Equal(["Open"], new StartupScanner(fx.Registry, fx.Tasks, null).ServicesAndDrivers().Select(e => e.Target));
        }
        finally
        {
            security.RemoveAccessRule(denied);
            locked.SetAccessControl(security);
        }
    }

    [Theory]
    [InlineData(@"""C:\Program Files\App\app.exe""", "--x", @"""C:\Program Files\App\app.exe"" --x")]
    [InlineData(@"C:\Program Files\App\app.exe", null, @"""C:\Program Files\App\app.exe""")]
    [InlineData(null, "--x", null)]
    public void ATaskCommandIsQuotedOnce(string? program, string? arguments, string? expected) =>
        Assert.Equal(expected, StartupScanner.TaskCommand(program, arguments));

    /// <summary>
    /// A service a tweak sets to another start type than Manual says so on the Services page and is locked there: the tweak
    /// is the better way (DiagTrack, SysMain). With risky changes allowed the page can change it too, and the engine's
    /// conflict check keeps the two from recording different originals. A tweak that sets Manual can share a service the
    /// page only sets to Manual: both write the same value.
    /// </summary>
    [Fact]
    public void AServiceATweakChangesIsNotChangedOnTheServicesPageToo()
    {
        var catalog = CatalogData.Current.Services;
        foreach (var tweak in TweakCatalog.Current.Tweaks)
            foreach (var action in tweak.Actions.OfType<ServiceAction>())
            {
                var note = catalog.Find(action.Name) ?? throw new Xunit.Sdk.XunitException($"{tweak.Id} changes {action.Name}, which services.json does not explain");
                var shared = note.Mode is ServiceMode.ManualOk or ServiceMode.Warn && action.StartType == ServiceStart.Manual;
                Assert.True(note.Mode == ServiceMode.Tweak || shared, $"{tweak.Id} sets {action.Name} to {action.StartType}; mark it \"tweak\" in services.json");
            }
    }
}
