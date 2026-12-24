using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Optimizer.Core.Actions;
using Optimizer.Core.Cleanup;

namespace Optimizer.Core.Tests;

/// <summary>
/// Windows.old: measured by Tunero, removed by Windows. The registry is the sandbox, Disk Cleanup is a recorder that never
/// starts, and the only folders are in the temp folder.
/// </summary>
public sealed class PreviousWindowsTests : IDisposable
{
    private const string Folder = @"C:\Windows.old";

    private readonly string _root = TestFolders.Create("previous");
    private readonly SandboxRegistry _registry = new();
    private readonly FakeProcesses _processes = new();

    public void Dispose()
    {
        _registry.Dispose();
        TestFolders.Delete(_root);
    }

    private void Handler(string name, params string[] values)
    {
        using var key = _registry.Open(Hive.Machine, $@"{PreviousWindows.VolumeCaches}\{name}", writable: true, create: true)!;
        foreach (var v in values) key.SetValue(v, 0, RegistryValueKind.DWord);
    }

    private string[] Values(string name)
    {
        using var key = _registry.Open(Hive.Machine, $@"{PreviousWindows.VolumeCaches}\{name}", writable: false)!;
        return key.GetValueNames();
    }

    private PreviousWindowsOutcome Remove(Func<string, bool> exists, params string[] others) =>
        PreviousWindows.Remove(_registry, _processes, Folder, others, exists);

    /// <summary>
    /// Disk Cleanup gets a profile of its own with this one entry in it, and nothing of the profile is left: a number another
    /// entry carries, even as "not selected", belongs to someone's own profile.
    /// </summary>
    [Fact]
    public void DiskCleanupRemovesThisEntryAlone()
    {
        Handler("Temporary Files", "StateFlags7391");
        Handler("Recycle Bin", "StateFlags0001");
        Handler(PreviousWindows.Handler);
        var gone = false;
        string[] during = [];
        _processes.Handler = (_, _) =>
        {
            during = Values(PreviousWindows.Handler);
            gone = true;
            return (0, "");
        };

        Assert.Equal(PreviousWindowsOutcome.Removed, Remove(_ => !gone));

        Assert.Equal(["cleanmgr.exe /sagerun:7392"], _processes.Calls);
        Assert.Equal(["StateFlags7392"], during);
        Assert.Empty(Values(PreviousWindows.Handler));
        Assert.Equal(["StateFlags7391"], Values("Temporary Files"));
        Assert.Equal(["StateFlags0001"], Values("Recycle Bin"));
    }

    [Fact]
    public void AFolderThatStaysIsReported()
    {
        Handler(PreviousWindows.Handler);
        Assert.Equal(PreviousWindowsOutcome.StillThere, Remove(_ => true));
        Assert.Empty(Values(PreviousWindows.Handler));

        // It ran out of time: the value goes too.
        _processes.Handler = (_, _) => throw new TimeoutException("cleanmgr.exe timed out");
        Assert.Equal(PreviousWindowsOutcome.StillThere, Remove(_ => true));
        Assert.Empty(Values(PreviousWindows.Handler));
    }

    /// <summary>Without Disk Cleanup or its entry nothing is started, and Windows Settings is the way left.</summary>
    [Fact]
    public void WithoutDiskCleanupNothingStarts()
    {
        Assert.Equal(PreviousWindowsOutcome.NotAvailable, Remove(_ => true));
        Handler("Temporary Files");
        Assert.Equal(PreviousWindowsOutcome.NotAvailable, Remove(_ => true));
        Assert.Empty(_processes.Calls);

        Handler(PreviousWindows.Handler);
        _processes.Handler = (_, _) => throw new Win32Exception(2);
        Assert.Equal(PreviousWindowsOutcome.NotAvailable, Remove(_ => true));
        Assert.Empty(Values(PreviousWindows.Handler));
    }

    /// <summary>Disk Cleanup goes through every drive: with a second Windows.old it would take one nobody was asked about.</summary>
    [Fact]
    public void AnotherDriveWithOneIsLeftToTheUser()
    {
        Handler(PreviousWindows.Handler);
        Assert.Equal(PreviousWindowsOutcome.OtherDrive, Remove(_ => true, @"D:\Windows.old"));
        Assert.Empty(_processes.Calls);
        // Nothing there any more: nothing to do either.
        Assert.Equal(PreviousWindowsOutcome.Removed, Remove(_ => false, @"D:\Windows.old"));
        Assert.Empty(_processes.Calls);
    }

    /// <summary>The cleanup itself never deletes this folder, whoever asks it to.</summary>
    [Fact]
    public void TheCleanupRefusesTheFolder()
    {
        var file = Path.Combine(_root, "Windows.old", "Windows", "notepad.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, new byte[100]);
        var category = Assert.Single(CleanupEngine.Categories(null, null, Path.Combine(_root, "Windows")), c => c.Id == PreviousWindows.CategoryId);

        Assert.Equal([Path.Combine(_root, "Windows.old")], category.Roots);
        Assert.True(category.RemovedByWindows);
        Assert.False(category.DefaultSelected);
        Assert.Throws<InvalidOperationException>(() => CleanupEngine.Clean(category));
        Assert.True(File.Exists(file));
        Assert.Equal(@"C:\Windows.old", PreviousWindows.Folder(@"C:\Windows\"));
    }

    /// <summary>
    /// The component store and System32 are the same files under two names: counted once. Files in the old accounts' own
    /// folders are counted apart, the shortcuts and desktop.ini files Windows puts there are not. A junction is not entered.
    /// </summary>
    [Fact]
    public void LinkedFilesCountOnceAndOwnFilesAreCounted()
    {
        var old = Path.Combine(_root, "Windows.old");
        var store = Write(@"Windows.old\Windows\WinSxS\x\kernel.dll", 1000);
        Directory.CreateDirectory(Path.Combine(old, @"Windows\System32"));
        Assert.True(CreateHardLinkW(Path.Combine(old, @"Windows\System32\kernel.dll"), store, IntPtr.Zero));
        Write(@"Windows.old\Users\me\Pictures\2024\sea.jpg", 300);
        Write(@"Windows.old\Users\me\Documents\letter.docx", 200);
        Write(@"Windows.old\Users\me\Desktop\Browser.lnk", 10);
        Write(@"Windows.old\Users\me\Documents\desktop.ini", 10);
        Write(@"Windows.old\Users\me\AppData\Local\cache.bin", 50);
        Write(@"Windows.old\Program Files\App\Documents\manual.pdf", 40);
        Write(@"outside\big.bin", 5000);
        TestFolders.Junction(Path.Combine(old, @"Users\me\Documents\My Music"), Path.Combine(_root, "outside"));

        var found = PreviousWindows.Measure(old);
        Assert.Equal(1000 + 300 + 200 + 10 + 10 + 50 + 40, found.Bytes);
        Assert.Equal(7, found.Files);
        Assert.Equal(2, found.OwnFiles);

        var scan = CleanupEngine.Scan(PreviousWindows.Category(Path.Combine(_root, "Windows")));
        Assert.Equal((found.Bytes, found.Files, 2), (scan.Bytes, scan.Files, scan.OwnFiles));
        Assert.Equal(found.Bytes, scan.BytesOn(Path.GetPathRoot(_root)!));
        Assert.Equal(default, PreviousWindows.Measure(Path.Combine(_root, "missing")));
    }

    /// <summary>More entries than one read of a folder returns, and a path beyond 260 characters.</summary>
    [Fact]
    public void LargeAndDeepFoldersAreReadInFull()
    {
        var many = Path.Combine(_root, "many");
        Directory.CreateDirectory(many);
        for (var i = 0; i < 1200; i++) File.WriteAllBytes(Path.Combine(many, $"a file with a rather long name {i:0000}.bin"), [1]);
        var deep = many;
        for (var i = 0; i < 8; i++) deep = Path.Combine(deep, new string('x', 40));
        Directory.CreateDirectory(deep);
        File.WriteAllBytes(Path.Combine(deep, "end.bin"), [1, 2]);
        Assert.Equal(new PreviousWindows.Contents(1202, 1201, 0), PreviousWindows.Measure(many));
    }

    private string Write(string relative, int bytes)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string name, string existing, IntPtr security);
}
