using System.Diagnostics;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;
using Xunit.Abstractions;

namespace Optimizer.App.Tests;

/// <summary>The search runs on every key: how long one takes on an index as full as on a PC whose pages all loaded.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class SearchSpeedTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _language = Loc.Instance.Language;

    public void Dispose() => Loc.Instance.SetLanguage(_language);

    [Fact]
    public void AKeyPressTakesLessThanTenMilliseconds()
    {
        Loc.Instance.SetLanguage("de");
        var index = new SearchIndex(TweakCatalog.Load(), CatalogData.Current);
        index.UpdateRuntime(SearchKind.Service, Rows("Services", 320));
        index.UpdateRuntime(SearchKind.ScheduledTask, Rows("Services", 260));
        index.UpdateRuntime(SearchKind.StartupEntry, Rows("Startup", 60));
        index.UpdateRuntime(SearchKind.InstalledProgram, Rows("Debloat", 220));
        index.UpdateRuntime(SearchKind.DebloatApp, Rows("Debloat", 130));
        var start = Stopwatch.GetTimestamp();
        index.Find("anfang"); // builds the index
        var build = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var worst = (Text: "", Time: 0.0);
        double all = 0;
        var steps = 0;
        foreach (var query in (string[])["pc langsam", "mausbeschleunigung ausschalten", "computer ist sehr langsam", "windows braucht lange zum hochfahren", "grafikkartentreiber", "bildschrim flackret", "xqzt wvu blorp", @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\HwSchMode"])
            for (var n = 2; n <= query.Length; n++)
            {
                var time = double.MaxValue;
                // The best of a few: what the search needs, not what another program on the machine took from it.
                for (var i = 0; i < 5; i++)
                {
                    var from = Stopwatch.GetTimestamp();
                    index.Find(query[..n], 20);
                    time = Math.Min(time, Stopwatch.GetElapsedTime(from).TotalMilliseconds);
                }
                all += time;
                steps++;
                if (time > worst.Time) worst = (query[..n], time);
            }
        output.WriteLine($"{all / steps:0.00} ms on average over {steps} key presses, the slowest {worst.Time:0.00} ms (\"{worst.Text}\"); the index took {build:0} ms");
        Assert.True(worst.Time < 10, $"\"{worst.Text}\" took {worst.Time:0.0} ms");
    }

    private static IEnumerable<(string, string, string, string)> Rows(string page, int count) => Enumerable.Range(0, count)
        .Select(i => (page, $"{page}Entry{i}", $"{page} Eintrag Nummer {i} von Beispiel", $"Verwaltet den Zugriff auf eine Einrichtung dieses Computers und meldet Änderungen an andere Programme, Teil {i}."));
}
