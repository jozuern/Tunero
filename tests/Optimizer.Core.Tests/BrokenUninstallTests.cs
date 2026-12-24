using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// A program whose uninstaller is missing or broken: told only with clear evidence, its entry leaves the uninstall list
/// saved and comes back with Undo, all in the registry sandbox. Also where a program's icon is read. No uninstaller is
/// ever started here: the commands are only read as text.
/// </summary>
public class BrokenUninstallTests
{
    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private static DesktopProgram Program(string? uninstall, string? productCode = null, bool perUser = false, bool system = false, bool noRemove = false, string? icon = null) =>
        new("Contoso Tool", "Contoso", "1.0", null, null, uninstall, productCode, perUser, $@"{(perUser ? "HKCU" : "HKLM")}\{Uninstall}\Contoso",
            InstallLocation: @"C:\Program Files\Contoso", DisplayIcon: icon, SystemComponent: system, NoRemove: noRemove);

    [Fact]
    public void OnlyAnUninstallerThatIsGoneForCertainCounts()
    {
        const string command = @"""C:\Program Files\Contoso\uninstall.exe"" /S";
        Assert.Equal(UninstallProblem.FileGone, BrokenUninstall.Find(Program(command), isGone: _ => true));
        Assert.Null(BrokenUninstall.Find(Program(command), isGone: _ => false));
        Assert.Equal(UninstallProblem.NoCommand, BrokenUninstall.Find(Program(null), isGone: _ => false));
        Assert.Equal(UninstallProblem.NoCommand, BrokenUninstall.Find(Program("  "), isGone: _ => false));
        // rundll32 is there; the DLL it loads is the uninstaller.
        Assert.Equal(UninstallProblem.FileGone, BrokenUninstall.Find(Program(@"rundll32.exe C:\Contoso\u.dll,Remove"), isGone: f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)));
        // The checked file is the one that would run.
        var asked = new List<string>();
        Assert.Null(BrokenUninstall.Find(Program(command), isGone: f =>
        {
            asked.Add(f);
            return false;
        }));
        Assert.Equal([@"C:\Program Files\Contoso\uninstall.exe"], asked.Distinct());
    }

    /// <summary>Windows Installer and hidden parts keep their own records; an entry without an uninstall on purpose is no broken one.</summary>
    [Fact]
    public void WindowsInstallerAndHiddenPartsAreLeftAlone()
    {
        foreach (var p in new[]
        {
            Program(null, productCode: "{11111111-2222-3333-4444-555555555555}"), Program("MsiExec.exe /X{11111111-2222-3333-4444-555555555555}"), Program("MsiExec.exe /X broken"),
            Program(null, system: true), Program(null, noRemove: true),
        })
        {
            Assert.Null(BrokenUninstall.Find(p, isGone: _ => true));
            Assert.Null(BrokenUninstall.RemoveEntry(p));
        }
    }

    /// <summary>A portable winget package is removed by winget, a command without a folder: its uninstaller is not missing.</summary>
    [Fact]
    public void APortableWingetPackageIsNotBroken() =>
        Assert.Null(BrokenUninstall.Find(Program("winget uninstall --product-code Contoso.Tool_Microsoft.Winget.Source_8wekyb3d8bbwe", perUser: true)));

    [Fact]
    public void AFileCountsAsGoneOnlyOnADriveThatIsThere()
    {
        var folder = TestFolders.Create("uninstaller");
        try
        {
            var file = Path.Combine(folder, "uninstall.exe");
            Assert.True(BrokenUninstall.IsGone(file));
            Assert.True(BrokenUninstall.IsGone(Path.Combine(folder, "sub", "uninstall.exe")));
            File.WriteAllText(file, "x");
            Assert.False(BrokenUninstall.IsGone(file));
            // Windows adds ".exe" to a command without it.
            Assert.False(BrokenUninstall.IsGone(Path.Combine(folder, "uninstall")));
            Assert.False(BrokenUninstall.IsGone(@"\\server\share\uninstall.exe"));
            Assert.False(BrokenUninstall.IsGone("uninstall.exe"));
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    [Theory]
    [InlineData(unchecked((int)0xC0000005), true)]
    [InlineData(unchecked((int)0xC0000135), true)]
    [InlineData(unchecked((int)0xE0434352), true)]
    [InlineData(unchecked((int)0xC000013A), false)] // its console window was closed
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(1602, false)]
    [InlineData(3010, false)]
    public void ACrashIsToldFromACancel(int code, bool crash) => Assert.Equal(crash, BrokenUninstall.IsCrash(code));

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(193, true)]
    [InlineData(216, true)]
    [InlineData(5, false)]
    [InlineData(1223, false)] // the question for administrator rights was refused
    public void AFileThatCannotStartIsToldFromARefusal(int error, bool broken) => Assert.Equal(broken, BrokenUninstall.CannotStart(error));

    [Fact]
    public void OnlyAWindowsInstallerProductGetsMicrosoftsHelp()
    {
        var msi = Program(null, productCode: "{11111111-2222-3333-4444-555555555555}");
        var command = Programs.Command(msi, _ => false)!;
        Assert.True(BrokenUninstall.InstallerFailed(msi, command, 1612));
        foreach (var code in new[] { 0, 3010, 1602, 1618 }) Assert.False(BrokenUninstall.InstallerFailed(msi, command, code));
        var own = Program(@"""C:\Program Files\Contoso\uninstall.exe""");
        Assert.False(BrokenUninstall.InstallerFailed(own, Programs.Command(own, _ => false)!, 1612));
    }

    /// <summary>Exactly the program's own key goes, saved with all its values; Undo puts it back, and the rest of the list stays.</summary>
    [Theory]
    [InlineData(Hive.Machine, Uninstall)]
    [InlineData(Hive.Machine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall")]
    [InlineData(Hive.User, Uninstall)]
    public async Task TheEntryLeavesTheListAndComesBack(Hive hive, string list)
    {
        using var fx = new EngineFixture();
        RegistryValue.Write(fx.Registry, hive, $@"{list}\Contoso", "DisplayName", "string", "Contoso Tool");
        RegistryValue.Write(fx.Registry, hive, $@"{list}\Contoso", "UninstallString", "string", @"""C:\Program Files\Contoso\uninstall.exe""");
        RegistryValue.Write(fx.Registry, hive, $@"{list}\Contoso", "EstimatedSize", "dword", "5800");
        RegistryValue.Write(fx.Registry, hive, $@"{list}\Other", "DisplayName", "string", "Other App");
        var before = Programs.Read(fx.Registry);
        var tweak = BrokenUninstall.RemoveEntry(before.Single(p => p.Name == "Contoso Tool"))!;

        var facts = new Facts().Set("os.build", 26300).Set("elevated", true);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(tweak, facts, new ApplyOptions { ContinueWithoutRestorePoint = true })).Outcome);
        Assert.Equal(["Other App"], Programs.Read(fx.Registry).Select(p => p.Name));
        // Gone on purpose: a program that lists itself again is not Windows taking a change back.
        Assert.Empty(fx.Engine.CheckDrift(facts));

        // After a restart of the app the backup alone still knows how to put it back.
        var engine = new TweakEngine(fx.Context, new Backup.BackupStore(fx.BackupRoot, secure: false), fx.RestorePoints, "test", 26300);
        Assert.True(engine.Revert(engine.Resolve(tweak.Id)!).Success);
        Assert.Equal(before, Programs.Read(fx.Registry));
    }

    [Fact]
    public void WhatStillStartsFromTheFolderIsNamed()
    {
        static StartupEntry Entry(string name, string? image) => new(StartupKind.Service, name, image, image, "here", Hive.Machine, true, name);
        var p = Program(null);
        Assert.Equal(["Contoso Helper"], BrokenUninstall.StillStarting(p,
        [
            Entry("Contoso Helper", @"C:\Program Files\Contoso\helper.exe"), Entry("Contoso Helper", @"c:\program files\contoso\bin\second.exe"),
            Entry("Neighbour", @"C:\Program Files\Contoso2\x.exe"), Entry("Nothing", null),
        ]));
    }

    [Theory]
    [InlineData(@"C:\App\app.exe", @"C:\App\app.exe", 0)]
    [InlineData(@"""C:\App\app.exe"",0", @"C:\App\app.exe", 0)]
    [InlineData(@"C:\App\app.dll,-104", @"C:\App\app.dll", -104)]
    [InlineData(@"C:\App, new\app.exe", @"C:\App, new\app.exe", 0)]
    [InlineData(@"C:\App\app.exe, 2 ", @"C:\App\app.exe", 2)]
    [InlineData("app.exe", null, 0)]
    [InlineData("", null, 0)]
    public void TheIconOfAnEntryIsAFileAndANumber(string value, string? path, int index)
    {
        var icon = IconFile.Parse(value, PathExpander.Machine);
        Assert.Equal(path, icon?.Path);
        Assert.Equal(index, icon?.Index ?? 0);
    }

    /// <summary>An entry without an icon: Windows Installer's own copy, or the file a Squirrel app keeps beside its updater. Another uninstaller's icon is not the program's.</summary>
    [Fact]
    public void AnEntryWithoutAnIconIsLookedUp()
    {
        using var r = new SandboxRegistry();
        const string icon = @"C:\WINDOWS\Installer\{303A9594-BB14-48B4-A6AD-A77117979543}\AppIcon.ico";
        RegistryValue.Write(r, Hive.Machine, @"SOFTWARE\Classes\Installer\Products\4959A30341BB4B846ADA7A1771795934", "ProductIcon", "string", icon);
        Assert.Equal(icon, IconFile.Of(Program(null, productCode: "{303A9594-BB14-48B4-A6AD-A77117979543}"), r)?.Path);
        Assert.Equal(@"C:\Apps\Discord\app.ico", IconFile.Of(Program(@"C:\Apps\Discord\Update.exe --uninstall", perUser: true), r)?.Path);
        Assert.Null(IconFile.Of(Program(@"""C:\Program Files\Contoso\uninstall.exe"" --uninstall"), r));
        Assert.Equal(@"C:\Apps\x.ico", IconFile.Of(Program(@"C:\Apps\Discord\Update.exe --uninstall", icon: @"C:\Apps\x.ico"), r)?.Path);
    }

    /// <summary>Only a file that is on a drive of this PC is opened for its icon: no network place, no folder, nothing that is gone.</summary>
    [Fact]
    public void AnIconIsReadOnlyFromAFileOnThisPc()
    {
        var folder = TestFolders.Create("icon");
        try
        {
            var file = Path.Combine(folder, "a.ico");
            File.WriteAllText(file, "x");
            Assert.True(new IconFile(file).MayRead());
            Assert.False(new IconFile(folder).MayRead());
            Assert.False(new IconFile(Path.Combine(folder, "gone.ico")).MayRead());
            Assert.False(new IconFile(@"\\server\share\a.ico").MayRead());
            Assert.False(new IconFile("//server/share/a.ico").MayRead());
            Assert.False(new IconFile("a.ico").MayRead());
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }
}
