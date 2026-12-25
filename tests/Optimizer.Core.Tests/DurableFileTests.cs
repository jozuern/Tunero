using Optimizer.Core.Backup;
using Optimizer.Core.Platform;
using Optimizer.Core.Updates;

namespace Optimizer.Core.Tests;

/// <summary>
/// A file that somebody reads at this moment (a page of Tunero, a virus scanner, the search index) cannot be replaced or
/// moved until they let go. That takes milliseconds, so it is tried again instead of failing the change it belongs to.
/// </summary>
public sealed class DurableFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tunero-durable").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Runs <paramref name="work"/> while a reader has <paramref name="file"/> open, who lets go a moment later.</summary>
    private static async Task WhileReadAsync(string file, Action work)
    {
        var reader = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        var task = Task.Run(work);
        // Not Task.Delay: it goes on on a thread of the pool, which under load comes only after the half second the work waits.
        Thread.Sleep(120);
        Assert.False(task.IsCompleted, "it did not wait for the reader");
        await reader.DisposeAsync();
        await task;
    }

    [Fact]
    public async Task AFileSomebodyReadsIsReplacedOnceTheyLetGo()
    {
        var file = Path.Combine(_folder, "data.json");
        DurableFile.WriteAllText(file, "old");
        await WhileReadAsync(file, () => DurableFile.WriteAllText(file, "new"));
        Assert.Equal("new", File.ReadAllText(file));
        Assert.Equal([file], Directory.GetFiles(_folder));
    }

    /// <summary>A file that stays locked: the error is the real one, the old content stays and no temporary file is left.</summary>
    [Fact]
    public void AFileThatStaysLockedKeepsItsContent()
    {
        var file = Path.Combine(_folder, "data.json");
        DurableFile.WriteAllText(file, "old");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Record.Exception(() => DurableFile.WriteAllText(file, "new"));
            Assert.True(error is IOException or UnauthorizedAccessException, $"{error}");
        }
        Assert.Equal("old", File.ReadAllText(file));
        Assert.Equal([file], Directory.GetFiles(_folder));
    }

    /// <summary>Waiting for somebody takes 500 ms, on a fast PC too: one of three tries on a busy one is shorter when nothing waits.</summary>
    private static void FailsAtOnce(Action write)
    {
        var fastest = Enumerable.Range(0, 3).Min(_ =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            write();
            return watch.ElapsedMilliseconds;
        });
        Assert.True(fastest < 400, $"it waited {fastest} ms");
    }

    /// <summary>Nobody lets go of a write protection: the error comes at once, not after the time a reader gets.</summary>
    [Fact]
    public void AWriteProtectedFileIsNotTriedAgain()
    {
        var file = Path.Combine(_folder, "data.json");
        DurableFile.WriteAllText(file, "old");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        try
        {
            FailsAtOnce(() => Assert.Throws<UnauthorizedAccessException>(() => DurableFile.WriteAllText(file, "new")));
            Assert.Equal("old", File.ReadAllText(file));
            Assert.Equal([file], Directory.GetFiles(_folder));
        }
        finally
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    /// <summary>What the window writes while the user waits is tried once.</summary>
    [Fact]
    public void WithoutPatienceALockedFileFailsAtOnce()
    {
        var file = Path.Combine(_folder, "data.json");
        DurableFile.WriteAllText(file, "old");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            FailsAtOnce(() =>
            {
                var error = Record.Exception(() => DurableFile.WriteAllText(file, "new", wait: false));
                Assert.True(error is IOException or UnauthorizedAccessException, $"{error}");
            });
        }
        DurableFile.WriteAllText(file, "new", wait: false);
        Assert.Equal("new", File.ReadAllText(file));
    }

    /// <summary>An update: a virus scanner has the exe open, which it just checked. The new one takes its place a moment later.</summary>
    [Fact]
    public async Task AnUpdateWaitsForWhoReadsTheExe()
    {
        var (running, fresh) = (Path.Combine(_folder, "Tunero.exe"), Path.Combine(_folder, "fresh.exe"));
        File.WriteAllText(running, "old");
        File.WriteAllText(fresh, "new");
        await WhileReadAsync(running, () => Updater.Install(fresh, running));
        Assert.Equal(("new", "old"), (File.ReadAllText(running), File.ReadAllText(running + ".old")));
    }

    /// <summary>Undo moves the record of a change to the history: the same reader is waited for.</summary>
    [Fact]
    public async Task ABackupSomebodyReadsIsArchivedOnceTheyLetGo()
    {
        var store = new BackupStore(_folder, secure: false);
        store.Save(new TweakBackup { TweakId = "test.one" });
        var file = Directory.GetFiles(_folder, "*.json", SearchOption.AllDirectories).Single(f => File.ReadAllText(f).Contains("test.one", StringComparison.Ordinal));
        await WhileReadAsync(file, () => store.Archive("test.one"));
        Assert.False(store.Exists("test.one"));
        Assert.False(File.Exists(file));
    }
}
