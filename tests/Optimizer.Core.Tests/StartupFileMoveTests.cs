using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// A file in a Startup folder is deleted by moving it into the app's data, and undo moves it back. Real files, all of them
/// below a temp folder. Only the elevated app in the VM shows the owner: Administrators while the file is kept, the old
/// one afterwards.
/// </summary>
public sealed class StartupFileMoveTests : IDisposable
{
    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true);
    private static readonly ApplyOptions Options = new() { ContinueWithoutRestorePoint = true };

    private readonly EngineFixture _fx = new();
    private readonly string _root = TestFolders.Create("startupfile");
    private readonly string _startup;

    public StartupFileMoveTests()
    {
        _startup = Path.Combine(_root, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
        Directory.CreateDirectory(_startup);
    }

    public void Dispose()
    {
        _fx.Dispose();
        TestFolders.Delete(_root);
    }

    private string KeptFolder => _fx.Context.KeptFolder;

    private string[] Kept() => Directory.Exists(KeptFolder) ? Directory.GetFiles(KeptFolder) : [];

    private string Put(string name, byte[] bytes)
    {
        var file = Path.Combine(_startup, name);
        File.WriteAllBytes(file, bytes);
        return file;
    }

    /// <summary>The deletion the Startup page offers for the file, built anew as the page does after every scan.</summary>
    private TweakDefinition DeletionOf(string name) =>
        StartupTweaks.Delete(new StartupScanner(_fx.Registry, _fx.Tasks, _root) { CommonStartupFolder = Path.Combine(_root, "no-startup") }.StartupFolders().Single(e => e.Name == name || e.Target!.EndsWith("|" + name, StringComparison.Ordinal)))!;

    private async Task<TweakDefinition> Delete(string name)
    {
        var delete = DeletionOf(name);
        var result = await _fx.Engine.ApplyAsync(delete, Facts, Options);
        Assert.True(result.Outcome == ApplyOutcome.Applied, $"{result.Outcome}: {result.Error}");
        return delete;
    }

    /// <summary>The undo after a restart of the app: from the files alone.</summary>
    private RevertResult UndoLater(TweakDefinition delete)
    {
        var engine = new TweakEngine(_fx.Context, new BackupStore(_fx.BackupRoot, secure: false), _fx.RestorePoints, "test", 26300);
        return engine.Revert(engine.Resolve(delete.Id)!);
    }

    private static string[] Rules(string file) =>
        new FileInfo(file).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Select(r => $"{r.IdentityReference} {r.FileSystemRights} {r.AccessControlType} {r.IsInherited}").Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public async Task ALargeFileComesBackByteForByte()
    {
        var bytes = new byte[60 * 1024 * 1024];
        new Random(7).NextBytes(bytes);
        var file = Put("Helper.exe", bytes);
        var everyone = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
        var info = new FileInfo(file);
        var security = info.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(everyone, FileSystemRights.Read, AccessControlType.Allow));
        info.SetAccessControl(security);
        DateTime created = new(2021, 3, 4, 5, 6, 7, DateTimeKind.Utc), modified = new(2022, 8, 9, 10, 11, 12, DateTimeKind.Utc);
        File.SetCreationTimeUtc(file, created);
        File.SetLastWriteTimeUtc(file, modified);
        File.SetAttributes(file, FileAttributes.Hidden | FileAttributes.ReadOnly);
        var rules = Rules(file);

        var delete = await Delete("Helper.exe");
        Assert.False(File.Exists(file));
        // Kept with the permissions of the folder it is in, not with its own.
        var kept = Assert.Single(Kept());
        Assert.DoesNotContain(Rules(kept), r => r.StartsWith(everyone.Value, StringComparison.Ordinal));
        // The backup only says what the file was like.
        Assert.All(Directory.GetFiles(_fx.Store.BackupFolder), f => Assert.InRange(new FileInfo(f).Length, 1, 64 * 1024));

        var undo = UndoLater(delete);
        Assert.True(undo.Success, string.Join("; ", undo.Errors));
        Assert.Empty(undo.AlreadyRevertedByWindows);
        Assert.Equal(SHA256.HashData(bytes), SHA256.HashData(await File.ReadAllBytesAsync(file)));
        Assert.Equal((created, modified), (File.GetCreationTimeUtc(file), File.GetLastWriteTimeUtc(file)));
        Assert.Equal(FileAttributes.Hidden | FileAttributes.ReadOnly, File.GetAttributes(file));
        Assert.Equal(rules, Rules(file));
        Assert.Empty(Kept());
        Assert.Null(_fx.Store.Get(delete.Id));
    }

    private static readonly string[] ZoneMark = ["[ZoneTransfer]", "ZoneId=3"];

    /// <summary>A script from the internet, read-only, with permissions, times and a second stream of its own.</summary>
    private string PutMarked(byte[] bytes)
    {
        var file = Put("Helper.cmd", bytes);
        File.WriteAllLines(file + ":Zone.Identifier", ZoneMark);
        File.WriteAllText(file + ":notes", "more");
        var info = new FileInfo(file);
        var security = info.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Read, AccessControlType.Allow));
        info.SetAccessControl(security);
        File.SetCreationTimeUtc(file, new DateTime(2021, 3, 4, 5, 6, 7, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(file, new DateTime(2022, 8, 9, 10, 11, 12, DateTimeKind.Utc));
        File.SetAttributes(file, FileAttributes.ReadOnly | FileAttributes.Hidden);
        return file;
    }

    /// <summary>To another drive a file cannot be moved: it is copied with everything that belongs to it, and compared.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void OnAnotherDriveTheFileIsCopied(bool there, bool back)
    {
        // Larger than one block of the copy.
        var bytes = new byte[(1 << 20) + 17];
        new Random(3).NextBytes(bytes);
        var file = PutMarked(bytes);
        var rules = Rules(file);
        var was = KeptFiles.Look(file)!;
        var name = Guid.NewGuid().ToString("N");

        KeptFiles.Keep(file, KeptFolder, name, there);
        Assert.False(File.Exists(file));
        var kept = Assert.Single(Kept());
        Assert.Equal(bytes, File.ReadAllBytes(kept));
        Assert.Equal(ZoneMark, File.ReadAllLines(kept + ":Zone.Identifier"));
        Assert.NotEqual(rules, Rules(kept));

        KeptFiles.PutBack(file, KeptFolder, name, was, back);
        Assert.Equal(bytes, File.ReadAllBytes(file));
        Assert.True(was.SameFile(KeptFiles.Look(file)));
        Assert.Equal(rules, Rules(file));
        // The mark that it came from the internet decides whether Windows warns before it runs.
        Assert.Equal(ZoneMark, File.ReadAllLines(file + ":Zone.Identifier"));
        Assert.Equal("more", File.ReadAllText(file + ":notes"));
        Assert.Empty(Kept());
        Assert.Equal([file], Directory.GetFiles(_startup));
    }

    /// <summary>
    /// The Startup folder belongs to the user, whose programs see the copy as soon as it exists: until it is finished, none
    /// of them can put another file or a link in its place, which would then get the name and the permissions.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NobodyCanSwapTheCopyWhileItIsMade(bool keeping)
    {
        var file = PutMarked([1, 2, 3]);
        var other = Path.Combine(_root, "other.txt");
        File.WriteAllText(other, "not yours");
        var rules = Rules(other);
        var was = KeptFiles.Look(file)!;
        var name = Guid.NewGuid().ToString("N");
        var tried = 0;
        void Swap(string folder)
        {
            var copy = Assert.Single(Directory.GetFiles(folder), f => f != file);
            Assert.ThrowsAny<IOException>(() => File.Delete(copy));
            Assert.ThrowsAny<IOException>(() => File.Move(copy, copy + "2"));
            Assert.ThrowsAny<IOException>(() => File.WriteAllText(copy, "changed"));
            Assert.ThrowsAny<SystemException>(() => File.Move(other, copy, overwrite: true));
            tried++;
        }

        KeptFiles.Keep(file, KeptFolder, name, copy: keeping, keeping ? _ => Swap(KeptFolder) : null);
        KeptFiles.PutBack(file, KeptFolder, name, was, copy: !keeping, keeping ? null : _ => Swap(_startup));
        Assert.Equal(1, tried);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(file));
        Assert.Equal(("not yours", rules.Length), (File.ReadAllText(other), Rules(other).Length));
        Assert.Equal([file], Directory.GetFiles(_startup));
    }

    /// <summary>A drive that writes something else than it was given: the file stays, and the bad copy goes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACopyThatIsNotTheSameIsDropped(bool keeping)
    {
        static void Damage(Microsoft.Win32.SafeHandles.SafeFileHandle copy) => RandomAccess.Write(copy, new byte[] { 99 }, 1);
        var file = PutMarked([1, 2, 3]);
        var rules = Rules(file);
        var was = KeptFiles.Look(file)!;
        var name = Guid.NewGuid().ToString("N");
        if (keeping)
        {
            Assert.Throws<IOException>(() => KeptFiles.Keep(file, KeptFolder, name, copy: true, Damage));
            Assert.Empty(Kept());
            Assert.Equal([1, 2, 3], File.ReadAllBytes(file));
            Assert.Equal(rules, Rules(file));
            Assert.True(was.SameFile(KeptFiles.Look(file)));
            Assert.Equal(ZoneMark, File.ReadAllLines(file + ":Zone.Identifier"));
            return;
        }
        KeptFiles.Keep(file, KeptFolder, name);
        Assert.Throws<IOException>(() => KeptFiles.PutBack(file, KeptFolder, name, was, copy: true, Damage));
        Assert.Empty(Directory.GetFiles(_startup));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Assert.Single(Kept())));
        KeptFiles.PutBack(file, KeptFolder, name, was);
        Assert.True(was.SameFile(KeptFiles.Look(file)));
    }

    /// <summary>A kept file with the name is another deletion's only copy: it is not written over, and the file stays.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AKeptFileIsNeverReplaced(bool copy)
    {
        var file = Put("Helper.lnk", [1, 2, 3]);
        var rules = Rules(file);
        var name = Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(KeptFolder);
        File.WriteAllBytes(Path.Combine(KeptFolder, name), [7]);
        Assert.Throws<IOException>(() => KeptFiles.Keep(file, KeptFolder, name, copy));
        Assert.Equal([7], File.ReadAllBytes(Assert.Single(Kept())));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(file));
        Assert.Equal(rules, Rules(file));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFileWithTheNameIsNeverReplaced(bool copy)
    {
        var file = Put("Helper.lnk", [1, 2, 3]);
        var was = KeptFiles.Look(file)!;
        var name = Guid.NewGuid().ToString("N");
        KeptFiles.Keep(file, KeptFolder, name, copy);
        File.WriteAllBytes(file, [9]);

        var ex = Assert.Throws<ChangeRefusedException>(() => KeptFiles.PutBack(file, KeptFolder, name, was, copy));
        Assert.Equal(TargetText.Of("refused.fileThere", "Helper.lnk"), ex.Reason);
        Assert.Equal([9], File.ReadAllBytes(file));
        Assert.Single(Kept());
        Assert.Equal([file], Directory.GetFiles(_startup));
    }

    /// <summary>The other names of a hard link share one set of permissions: locking the kept file must not lock them.</summary>
    [Fact]
    public void AnotherNameOfTheFileKeepsItsPermissions()
    {
        var other = Path.Combine(_root, "other.exe");
        File.WriteAllBytes(other, [1, 2, 3]);
        var file = Path.Combine(_startup, "Helper.exe");
        using (var mk = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /H \"{file}\" \"{other}\"") { CreateNoWindow = true, UseShellExecute = false })!) mk.WaitForExit();
        Assert.True(File.Exists(file));
        var rules = Rules(other);
        KeptFiles.Keep(file, KeptFolder, Guid.NewGuid().ToString("N"));
        Assert.Equal(rules, Rules(other));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(other));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Assert.Single(Kept())));
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task AFileInUseStaysAndTheReasonSaysSo()
    {
        var file = Put("Helper.exe", [1, 2, 3]);
        var rules = Rules(file);
        var delete = DeletionOf("Helper.exe");
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            var result = await _fx.Engine.ApplyAsync(delete, Facts, Options);
            Assert.Equal(ApplyOutcome.Failed, result.Outcome);
            Assert.False(result.LeftChanged);
            Assert.Contains("A program is using \"Helper.exe\"", result.ErrorIn("en"), StringComparison.Ordinal);
            Assert.Contains("Ein Programm benutzt \"Helper.exe\"", result.ErrorIn("de"), StringComparison.Ordinal);
        }
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(file));
        Assert.Equal(rules, Rules(file));
        Assert.Empty(Kept());
        Assert.Null(_fx.Store.Get(delete.Id));

        await Delete("Helper.exe");
        Assert.False(File.Exists(file));
    }

    /// <summary>The kept file is the only one there is, so the undo waits until the name is free instead of giving up.</summary>
    [Fact]
    public async Task UndoWaitsUntilTheNameIsFree()
    {
        var file = Put("Helper.lnk", [1, 2, 3]);
        var delete = await Delete("Helper.lnk");
        Put("Helper.lnk", [4, 5]);

        var undo = UndoLater(delete);
        Assert.False(undo.Success);
        Assert.Contains("wieder eine Datei namens \"Helper.lnk\"", Assert.Single(undo.Errors).In("de"), StringComparison.Ordinal);
        Assert.Equal([4, 5], await File.ReadAllBytesAsync(file));
        Assert.Single(Kept());
        Assert.NotNull(_fx.Store.Get(delete.Id));

        File.Delete(file);
        Assert.True(UndoLater(delete).Success);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(file));
        Assert.Empty(Kept());
    }

    [Fact]
    public async Task TheSameFileThereAgainEndsTheChange()
    {
        var file = Put("Helper.lnk", [1, 2, 3]);
        var delete = await Delete("Helper.lnk");
        Put("Helper.lnk", [1, 2, 3]);
        Assert.True(UndoLater(delete).Success);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(file));
        Assert.Empty(Kept());
        Assert.Null(_fx.Store.Get(delete.Id));
    }

    /// <summary>Its program put the shortcut back and it is deleted again: undo gives that one, and only it is kept.</summary>
    [Fact]
    public async Task DeletedAgainOnlyTheNewerFileIsKept()
    {
        var file = Put("Helper.lnk", [1, 2, 3]);
        await Delete("Helper.lnk");
        Put("Helper.lnk", [4, 5]);
        var delete = await Delete("Helper.lnk");
        Assert.Equal([4, 5], await File.ReadAllBytesAsync(Assert.Single(Kept())));
        Assert.True(UndoLater(delete).Success);
        Assert.Equal([4, 5], await File.ReadAllBytesAsync(file));
        Assert.Empty(Kept());
    }

    /// <summary>An entry whose first deletion was made by version 1.x (its bytes are in the backup) and which is deleted again.</summary>
    [Fact]
    public async Task ADeletionOfAnOlderVersionIsTakenOver()
    {
        var file = Put("Helper.lnk", [1, 2, 3]);
        var now = DeletionOf("Helper.lnk");
        var older = new TweakDefinition { Id = now.Id, Docs = now.Docs, Subject = now.Subject, Category = now.Category, Impact = now.Impact, Hidden = true, Actions = [new StartupFileDeleteAction { Path = file }] };
        Assert.Equal(ApplyOutcome.Applied, (await _fx.Engine.ApplyAsync(older, Facts, Options)).Outcome);
        Assert.Equal("file", Assert.Single(_fx.Store.Get(now.Id)!.Entries).Original.Kind);

        Put("Helper.lnk", [4, 5]);
        await Delete("Helper.lnk");
        Assert.Equal(StartupFileMoveAction.FileKind, Assert.Single(_fx.Store.Get(now.Id)!.Entries).Original.Kind);
        Assert.True(UndoLater(now).Success);
        Assert.Equal([4, 5], await File.ReadAllBytesAsync(file));
    }

    [Fact]
    public async Task WithoutTheKeptFileOrTheFolderTheUndoSaysWhy()
    {
        var file = Put("Helper.lnk", [1, 2, 3]);
        var delete = await Delete("Helper.lnk");
        Directory.Delete(_startup);
        Assert.Contains("The folder \"", Assert.Single(UndoLater(delete).Errors).In("en"), StringComparison.Ordinal);
        Directory.CreateDirectory(_startup);

        File.Delete(Assert.Single(Kept()));
        Assert.Contains("\"Helper.lnk\" that Tunero kept is gone", Assert.Single(UndoLater(delete).Errors).In("en"), StringComparison.Ordinal);
        Assert.False(File.Exists(file));
        Assert.NotNull(_fx.Store.Get(delete.Id));
    }

    [Fact]
    public void TheConfirmationNamesTheSizeAndSaysRemoved()
    {
        Put("Helper.lnk", new byte[1400]);
        var line = Assert.Single(_fx.Engine.Preview(DeletionOf("Helper.lnk")));
        Assert.Equal(("file of 1,400 bytes", "removed"), (Labels.Current.Display("en", line.Before), Labels.Current.Display("en", line.After)));
        Assert.Equal(("Datei mit 1.400 Byte", "entfernt"), (Labels.Current.Display("de", line.Before), Labels.Current.Display("de", line.After)));
    }

    /// <summary>A Startup folder that is a link leads the elevated app elsewhere: nothing is offered as deletable there.</summary>
    [Fact]
    public async Task AFileBehindALinkIsLeftAlone()
    {
        var elsewhere = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        await File.WriteAllBytesAsync(Path.Combine(elsewhere, "Helper.lnk"), [1]);
        Directory.Delete(_startup);
        TestFolders.Junction(_startup, elsewhere);
        var delete = new TweakDefinition
        {
            Id = "startup.delete.startupfolder.test", Docs = "startup.delete", Category = "Startup", Hidden = true,
            Impact = new ImpactInfo { Basis = "situational", Effect = ["none"] },
            Actions = [new StartupFileMoveAction { Path = Path.Combine(_startup, "Helper.lnk"), KeptAs = Guid.NewGuid().ToString("N") }],
        };
        Assert.Equal(ApplyOutcome.Blocked, (await _fx.Engine.ApplyAsync(delete, Facts, Options)).Outcome);
        Assert.True(File.Exists(Path.Combine(elsewhere, "Helper.lnk")));
        Assert.Throws<FolderNotHeldException>(() => KeptFiles.Keep(Path.Combine(_startup, "Helper.lnk"), KeptFolder, Guid.NewGuid().ToString("N")));
        Assert.True(File.Exists(Path.Combine(elsewhere, "Helper.lnk")));
    }

    /// <summary>A search for a cause turns the deletion off and on again without an undo.</summary>
    [Fact]
    public async Task ASearchPutsTheFileBackAndTakesItAwayAgain()
    {
        var file = Put("Helper.lnk", [1, 2, 3]);
        var delete = await Delete("Helper.lnk");
        var change = _fx.Engine.Snapshot(_fx.Store.Get(delete.Id)!, delete, out var complete)!;
        Assert.True(complete);
        Assert.Null(_fx.Engine.Switch(change, on: false));
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(file));
        Assert.Null(_fx.Engine.Switch(change, on: false));
        Assert.Null(_fx.Engine.Switch(change, on: true));
        Assert.False(File.Exists(file));
        Assert.True(UndoLater(delete).Success);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(file));
    }

    /// <summary>A backup somebody changed cannot make the undo take a file from, or put it, anywhere else.</summary>
    [Theory]
    [InlineData(@"C:\Windows\System32\drivers\etc\hosts", "0123456789abcdef0123456789abcdef")]
    [InlineData(@"C:\Users\a\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\x.lnk", @"..\..\secret")]
    [InlineData(@"C:\Users\a\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\x.lnk", "")]
    public void OnlyAStartupFileAndAKeptNameAreAccepted(string path, string kept)
    {
        var action = new StartupFileMoveAction { Path = path, KeptAs = kept };
        Assert.Throws<InvalidOperationException>(() => action.Restore(_fx.Context, new StoredValue(true, StartupFileMoveAction.FileKind, "{}")));
        Assert.Throws<InvalidOperationException>(() => action.Apply(_fx.Context));
    }
}
