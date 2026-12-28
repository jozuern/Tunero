using Optimizer.Core.Findings;
using Optimizer.Core.History;

namespace Optimizer.Core.Tests;

/// <summary>history.jsonl itself: what a damaged or foreign line costs, two writers at once, the limits, and Delete history.</summary>
public sealed class HistoryStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.FromHours(1));

    private readonly string _folder = TestFolders.Create("history");
    private HistoryStore Store => new(_folder, secure: false, () => Now);

    public void Dispose() => TestFolders.Delete(_folder);

    private static QuickFixRecord Fix(string name, int daysAgo = 0) => new() { Fix = name, Run = name, Time = Now.AddDays(-daysAgo) };

    private static ScanRecord Scan(int daysAgo, int results = 0) => new()
    {
        Profile = "gaming", Score = 90, Time = Now.AddDays(-daysAgo),
        Results = Enumerable.Range(0, results).Select(i => new ResultEntry($"F{i}.check", FindingStatus.Ok)).ToList(),
    };

    private List<string> Fixes() => Store.Read().OfType<QuickFixRecord>().Select(r => r.Fix).ToList();

    [Fact]
    public void RecordsComeBackInTheOrderTheyWereWritten()
    {
        Assert.Empty(Store.Read());
        Assert.True(Store.Append([Fix("a"), Fix("b")]));
        Assert.True(Store.Append([Fix("c")]));
        Assert.Equal(["a", "b", "c"], Fixes());
        Assert.Equal(3, File.ReadAllText(Store.File).Count(ch => ch == '\n'));
    }

    /// <summary>A power loss cut the last line off: it is lost, the lines before it and the next one written are not.</summary>
    [Fact]
    public void ACutOffLineCostsOnlyItself()
    {
        Store.Append([Fix("a"), Fix("b")]);
        using (var file = new FileStream(Store.File, FileMode.Open)) file.SetLength(file.Length - 20);
        Assert.Equal(["a"], Fixes());
        Store.Append([Fix("c")]);
        Assert.Equal(["a", "c"], Fixes());
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"kind":"somethingNew","format":1,"time":"2026-12-01T10:00:00+01:00"}""")]
    [InlineData("""{"kind":"quickFix","fix":"x","format":2,"time":"2026-12-01T10:00:00+01:00"}""")]
    [InlineData("""{"kind":"quickFix","format":1,"time":"2026-12-01T10:00:00+01:00"}""")]
    [InlineData("""{"kind":"quickFix","fix":null,"format":1,"time":"2026-12-01T10:00:00+01:00"}""")]
    [InlineData("""{"kind":"quickFix","fix":"without a time","format":1}""")]
    [InlineData("""{"kind":"scan","profile":"gaming","score":1,"results":[null],"format":1,"time":"2026-12-01T10:00:00+01:00"}""")]
    [InlineData("""{"kind":"scan","profile":"gaming","score":1,"results":null,"format":1,"time":"2026-12-01T10:00:00+01:00"}""")]
    public void ALineThatCannotBeReadIsPassedOver(string line)
    {
        Store.Append([Fix("a")]);
        File.AppendAllText(Store.File, line + "\n");
        Store.Append([Fix("b")]);
        Assert.Equal(2, Store.Read().Count);
    }

    /// <summary>A newer version adds a property, a source or a status: the rest of the line still counts.</summary>
    [Fact]
    public void UnknownFieldsAndNamesDoNotLoseTheRecord()
    {
        File.WriteAllLines(Store.File,
        [
            """{"extra":{"a":[1]},"fix":"Dns","kind":"quickFix","source":"Phone","result":7,"format":1,"time":"2026-12-01T10:00:00+01:00"}""",
            """{"kind":"scan","profile":"gaming","score":1,"results":[{"key":"A.x","status":"Maybe","more":1}],"facts":{"moon":"full"},"format":1,"time":"2026-12-01T10:00:00+01:00"}""",
        ]);
        var records = Store.Read();
        var fix = Assert.IsType<QuickFixRecord>(records[0]);
        Assert.Equal(("Dns", HistorySource.Unknown, HistoryResult.Unknown), (fix.Fix, fix.Source, fix.Result));
        Assert.Equal(FindingStatus.Unknown, Assert.Single(Assert.IsType<ScanRecord>(records[1]).Results).Status);
    }

    /// <summary>
    /// The window and a command line run write at the same time: no line is lost or mixed with another. Four that never pause
    /// are more than a PC has, and each write is flushed to the disk: on a slow one a writer waits longer than two seconds.
    /// </summary>
    [Fact]
    public async Task TwoWritersAtOnceLoseNothing()
    {
        await Task.WhenAll(Enumerable.Range(0, 4).Select(w => Task.Run(() =>
        {
            var store = new HistoryStore(_folder, secure: false, wait: TimeSpan.FromMinutes(1));
            for (var i = 0; i < 25; i++) Assert.True(store.Append([Fix($"{w}-{i}"), Fix($"{w}-{i}+")]));
        })));
        Assert.Equal(200, Fixes().Distinct().Count());
        Assert.Equal(200, File.ReadAllLines(Store.File).Length);
    }

    /// <summary>Another process holds the lock and does not let go: the write gives up instead of failing the change it belongs to.</summary>
    [Fact]
    public void AWriteThatCannotGetTheLockSaysSo()
    {
        Store.Append([Fix("a")]);
        using var other = new FileStream(Path.Combine(_folder, "history.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Assert.False(Store.Append([Fix("b")]));
        Assert.Equal(["a"], Fixes());
    }

    [Fact]
    public void WhatIsOlderThanTwoYearsGoes()
    {
        Store.Start(() => [Fix("old", daysAgo: 731), Fix("kept", daysAgo: 729)], "first");
        // A line of a newer version is kept by its time, although this one cannot read it.
        File.AppendAllText(Store.File, """{"kind":"somethingNew","format":9,"time":"2026-12-01T10:00:00+01:00"}""" + "\n");
        Store.Prune();
        Assert.Equal(["kept"], Fixes());
        Assert.Contains("somethingNew", File.ReadAllText(Store.File), StringComparison.Ordinal);
        // Who has taken over the backups is still known.
        Assert.False(Store.Start(() => [], "first"));
        Assert.True(Store.Start(() => [], "second"));
    }

    /// <summary>A virus scanner or a backup program has the file when it is read for the second time: not readable now is not empty.</summary>
    [Fact]
    public void AFileThatCannotBeReadNowIsNotReplaced()
    {
        Store.Append([Fix("old", daysAgo: 731), Fix("kept")]);
        FileStream? other = null;
        var asked = 0;
        var store = new HistoryStore(_folder, secure: false, () =>
        {
            // The clock is asked before each of the two reads. Others may delete or replace the file, but not read it.
            if (++asked == 2) other = new FileStream(Store.File, FileMode.Open, FileAccess.Read, FileShare.Delete);
            return Now;
        });
        store.Prune();
        Assert.NotNull(other);
        other.Dispose();
        Assert.Equal(["old", "kept"], Fixes());
        store.Prune();
        Assert.Equal(["kept"], Fixes());
    }

    [Fact]
    public void NothingToPruneLeavesTheFileAlone()
    {
        Store.Append([Fix("a", daysAgo: 10)]);
        var written = File.GetLastWriteTimeUtc(Store.File);
        Store.Prune();
        Assert.Equal(written, File.GetLastWriteTimeUtc(Store.File));
    }

    /// <summary>Too large: the oldest scans go, the changes of the same time stay, and the newest scan does.</summary>
    [Fact]
    public void TheSizeLimitTakesOldScansFirst()
    {
        // About 100 KB a scan: 60 are over the limit.
        Store.Append(Enumerable.Range(0, 60).SelectMany(i => new HistoryRecord[] { Fix($"fix{i}", 60 - i), Scan(60 - i, results: 2500) }).ToList());
        Assert.True(new FileInfo(Store.File).Length > HistoryStore.MaxBytes);
        Store.Prune();
        Assert.True(new FileInfo(Store.File).Length <= HistoryStore.MaxBytes);
        Assert.Equal(60, Fixes().Count);
        var scans = Store.Read().OfType<ScanRecord>().ToList();
        Assert.InRange(scans.Count, 20, 59);
        Assert.Equal(Now.AddDays(-1), scans[^1].Time);
    }

    /// <summary>Delete history: nothing is left, and the backups are not taken over again at the next start.</summary>
    [Fact]
    public void ADeletedHistoryStaysEmpty()
    {
        Assert.True(Store.Start(() => [Fix("from a backup")]));
        Assert.False(Store.Start(() => throw new InvalidOperationException("only once")));
        Assert.Equal(["from a backup"], Fixes());
        Assert.True(Store.Clear());
        Assert.Empty(Store.Read());
        Assert.False(Store.Start(() => [Fix("from a backup")]));
        Assert.Empty(Store.Read());
        Store.Append([Fix("later")]);
        Assert.Equal(["later"], Fixes());
    }

    [Fact]
    public void RunsAreGroupedAndFiltered()
    {
        HistoryRecord[] records =
        [
            new ChangeRecord { Tweak = "a", Run = "1", Time = Now.AddDays(-3) },
            new ChangeRecord { Tweak = "b", Run = "1", Time = Now.AddDays(-3).AddSeconds(5) },
            Scan(2),
            Scan(2),
            new CleanupRecord { Bytes = 5, Run = "2", Source = HistorySource.CommandLine, Time = Now.AddDays(-1) },
            new UndoRecord { Tweak = "a", Run = "3", Time = Now },
        ];
        var runs = HistoryRuns.From(records);
        Assert.Equal(["3", "2", null, null, "1"], runs.Select(r => r.Id));
        Assert.Equal(2, runs[^1].Records.Count);
        Assert.Equal(HistorySource.CommandLine, runs[1].Source);
        Assert.Null(runs[2].Source);

        var day = DateOnly.FromDateTime(Now.AddDays(-1).LocalDateTime);
        Assert.Equal(["2"], HistoryRuns.From(records, new HistoryFilter(day, day)).Select(r => r.Id));
        Assert.Equal(["3", "1"], HistoryRuns.From(records, new HistoryFilter(Kinds: new HashSet<HistoryKind> { HistoryKind.Change, HistoryKind.Undo })).Select(r => r.Id));
    }
}
