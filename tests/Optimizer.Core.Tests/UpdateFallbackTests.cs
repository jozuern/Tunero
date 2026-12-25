using System.Security.Cryptography;
using Optimizer.Core.Updates;

namespace Optimizer.Core.Tests;

/// <summary>
/// The previous exe after a self-update: kept until the new version has finished its first scan, offered when the last
/// start never got that far, and started only when it is the file the update replaced. The exes are text files in a temp
/// folder and the start is recorded, so nothing runs.
/// </summary>
public sealed class UpdateFallbackTests : IDisposable
{
    private readonly string _folder = TestFolders.Create("fallback");
    private readonly string _data = TestFolders.Create("fallback-data");
    private readonly List<string> _started = [];
    private bool _trusted = true;
    private Version? _oldVersion = new(1, 8, 5);
    private readonly Dictionary<int, long> _running = new() { [Environment.ProcessId] = 100 };

    private string Exe => Path.Combine(_folder, "Tunero.exe");
    private string Old => Exe + ".old";
    private string Record => Path.Combine(_data, UpdateFallback.RecordName);

    /// <summary>One start of the updated version.</summary>
    private UpdateFallback Start(string version = "2.0.0") =>
        new(Exe, _data, Version.Parse(version), _ => _trusted, _ => _oldVersion, id => _running.TryGetValue(id, out var at) ? at : null);

    private void Updated()
    {
        File.WriteAllText(Exe, "new");
        File.WriteAllText(Old, "old");
        File.WriteAllText(Path.Combine(_data, "Tunero-2.0.0.exe"), "new");
    }

    /// <summary>The process of an earlier start is gone: its id may belong to another program by now.</summary>
    private void NextProcess() => _running[Environment.ProcessId]++;

    public void Dispose()
    {
        TestFolders.Delete(_folder);
        TestFolders.Delete(_data);
    }

    [Fact]
    public void ThePreviousExeStaysUntilTheFirstScanIsThrough()
    {
        Updated();
        Assert.True(UpdateFallback.IsOpen(Exe));
        var first = Start();
        Assert.Null(first.Begin());
        Assert.True(first.Available);
        Assert.True(File.Exists(Old));
        Assert.True(UpdateFallback.IsOpen(Exe));

        first.Finish();
        Assert.False(first.Available);
        Assert.False(UpdateFallback.IsOpen(Exe));
        Assert.Equal(["Tunero.exe"], Directory.EnumerateFiles(_folder).Select(Path.GetFileName));
        Assert.Empty(Directory.EnumerateFiles(_data));
        NextProcess();
        Assert.Null(Start().Begin());
    }

    /// <summary>The start before this one died, was ended, or showed an error: the next one offers the version before the update, until one gets through.</summary>
    [Fact]
    public void AStartThatNeverGotThroughIsFollowedByTheQuestion()
    {
        Updated();
        Start().Begin();
        NextProcess();
        var second = Start();
        Assert.Equal("1.8.5", second.Begin());
        second.TryAgain();
        NextProcess();
        Assert.Equal("1.8.5", Start().Begin());

        // Closed before the scan was through: no failure.
        var third = Start();
        third.Begin();
        third.TryAgain();
        third.ClosedEarly();
        NextProcess();
        Assert.Null(Start().Begin());
    }

    /// <summary>The window of another session still scans: this start neither asks nor takes over its note.</summary>
    [Fact]
    public void AStartThatIsStillRunningIsNoFailedOne()
    {
        Updated();
        Start().Begin();
        var note = File.ReadAllText(Record);
        Assert.Null(Start().Begin());
        Assert.Equal(note, File.ReadAllText(Record));
    }

    [Fact]
    public void GoingBackSwapsTheExesAndStartsThePreviousOne()
    {
        Updated();
        Start().Begin();
        NextProcess();
        var second = Start();
        second.Begin();

        Assert.True(second.GoBack(_started.Add));

        Assert.Equal([Exe], _started);
        Assert.Equal("old", File.ReadAllText(Exe));
        // The version that failed takes the name every version removes at its start.
        Assert.Equal("new", File.ReadAllText(Old));
        Assert.False(File.Exists(Record));
        Assert.False(File.Exists(Exe + ".new"));

        // The previous version starts and finds a newer ".old": nothing to go back to, it goes.
        _oldVersion = new(2, 0, 0);
        Assert.Null(Start("1.8.5").Begin());
        Assert.False(File.Exists(Old));
    }

    /// <summary>
    /// The attack: the exe lies in Downloads, and a program of the user puts its own file at ".old" after the first start.
    /// Going back would start it as administrator without a prompt.
    /// </summary>
    [Fact]
    public void ASwappedPreviousExeIsNotStarted()
    {
        Updated();
        Start().Begin();
        File.WriteAllText(Old, "planted");
        NextProcess();
        var second = Start();
        second.Begin();
        Assert.False(second.GoBack(_started.Add));
        Assert.Empty(_started);
        Assert.Equal("new", File.ReadAllText(Exe));
        Assert.Equal("planted", File.ReadAllText(Old));
    }

    /// <summary>Swapped before the first start already: only a file with the publisher's signature and an older version counts.</summary>
    [Theory]
    [InlineData(false, "1.8.5")]
    [InlineData(true, "2.0.0")]
    [InlineData(true, "2.1.0")]
    [InlineData(true, null)]
    public void AFileThatIsNoEarlierTuneroIsNeverOffered(bool trusted, string? version)
    {
        Updated();
        (_trusted, _oldVersion) = (trusted, version is null ? null : Version.Parse(version));
        var first = Start();
        Assert.Null(first.Begin());
        Assert.False(first.Available);
        Assert.False(File.Exists(Old));
        Assert.False(File.Exists(Record));
        Assert.False(first.GoBack(_started.Add));
        Assert.Empty(_started);
    }

    /// <summary>A link at the ".old" name is not the exe the update moved there, whatever it points to.</summary>
    [Fact]
    public void ALinkedFolderIsNotFollowed()
    {
        var real = Directory.CreateDirectory(Path.Combine(_folder, "real")).FullName;
        var link = Path.Combine(_folder, "link");
        File.WriteAllText(Path.Combine(real, "Tunero.exe"), "new");
        File.WriteAllText(Path.Combine(real, "Tunero.exe.old"), "old");
        TestFolders.Junction(link, real);
        var fallback = new UpdateFallback(Path.Combine(link, "Tunero.exe"), _data, new Version(2, 0, 0), _ => true, _ => _oldVersion, _ => null);
        Assert.Null(fallback.Begin());
        Assert.False(fallback.Available);
    }

    /// <summary>The previous exe does not start (antivirus) or changed at the last moment: this version stays in its place, and the next start can ask again.</summary>
    [Fact]
    public void WhenThePreviousExeDoesNotStartEverythingStaysWhereItWas()
    {
        Updated();
        Start().Begin();
        NextProcess();
        var second = Start();
        second.Begin();
        Assert.False(second.GoBack(_ => throw new System.ComponentModel.Win32Exception(225)));
        Assert.Equal("new", File.ReadAllText(Exe));
        Assert.Equal("old", File.ReadAllText(Old));
        Assert.True(second.Available);
        Assert.True(File.Exists(Record));
    }

    /// <summary>A second update before the first one got through: the note of the version in between does not count for this one.</summary>
    [Fact]
    public void ANoteOfAnotherVersionIsWrittenAnew()
    {
        Updated();
        Start().Begin();
        NextProcess();
        File.WriteAllText(Old, "2.0.0");
        _oldVersion = new(2, 0, 0);
        Assert.Null(Start("2.0.1").Begin());
        Assert.Contains(Convert.ToHexString(SHA256.HashData("2.0.0"u8)), File.ReadAllText(Record), StringComparison.Ordinal);

        // A note nobody can read is no note: the exe is checked again.
        File.WriteAllText(Record, "{");
        Assert.Null(Start("2.0.1").Begin());
        Assert.Contains("2.0.0", File.ReadAllText(Record), StringComparison.Ordinal);
    }
}
