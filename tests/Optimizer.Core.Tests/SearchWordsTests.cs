using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// How the search reads a query: filler words, word families, typing errors, and registry locations as guides write them.
/// What people type and what they get first is in SearchQueryTests (Optimizer.App.Tests), one line per query.
/// </summary>
public class SearchWordsTests
{
    private static SearchEngine Engine(params SearchItem[] items)
    {
        var engine = new SearchEngine();
        engine.SetStatic(items);
        return engine;
    }

    private static SearchItem Item(string title, params string[] keywords) => new(SearchKind.Tool, "Tools", title, title, "", keywords);

    private static SearchEngine Catalog(string lang)
    {
        var engine = new SearchEngine();
        engine.SetStatic(SearchEngine.CatalogItems(TweakCatalog.Current, CatalogData.Current.NotIncluded, lang));
        return engine;
    }

    /// <summary>A word in two families would make one of them unreachable, and a filler in a family would never be looked for.</summary>
    [Fact]
    public void EveryWordHasOneMeaning()
    {
        var words = SearchEngine.SearchWords.Current;
        var fillers = words.Fillers.Values.SelectMany(f => f).Select(SearchEngine.Normalize).ToHashSet();
        var family = words.Families.SelectMany(f => f.Select(SearchEngine.Normalize).Distinct()).ToList();
        Assert.Empty(family.GroupBy(w => w).Where(g => g.Count() > 1).Select(g => g.Key));
        Assert.DoesNotContain(family, fillers.Contains);
        // The first word stands for its family, so it is one word.
        Assert.All(words.Families, f => Assert.DoesNotContain(' ', SearchEngine.Normalize(f[0])));
    }

    [Theory]
    [InlineData("why is my pc so slow", "slow")]
    [InlineData("144hz", "hz")]
    [InlineData("60 hz", "hz")]
    [InlineData("turn off wi-fi", "off wifi")]
    // Nothing but fillers or a number: then they are what somebody looks for.
    [InlineData("my pc", "my pc")]
    [InlineData("2026", "2026")]
    public void AQueryIsReadByItsWords(string query, string words) =>
        Assert.Equal(words.Split(' '), SearchVocabulary.Current.Terms(SearchEngine.Normalize(query)));

    [Theory]
    [InlineData("bluetooth", "blutooth", true)]
    [InlineData("bluetooth", "bluettooth", true)]
    [InlineData("bluetooth", "bluetooht", true)]
    [InlineData("bluetooth", "bluetooto", true)]
    [InlineData("bluetooth", "bluetooth", false)]
    [InlineData("bluetooth", "blutoth", false)]
    // People rarely miss the first letter, and allowing it finds far more wrong words than right ones.
    [InlineData("maus", "haus", false)]
    public void OneLetterMayBeWrong(string word, string typed, bool near)
    {
        Assert.Equal(near, SearchEngine.IsNear(word, typed));
        Assert.Equal(near, SearchEngine.IsNear(typed, word));
    }

    [Fact]
    public void WithoutAMatchTheClosestShows()
    {
        var engine = Engine(Item("Bluetooth restart"), Item("Driver update", "treiber"), Item("Disk check"), Item("Dark mode", "dunkelmodus"));
        (string Query, string First)[] close = [("blutooth", "Bluetooth restart"), ("treiberupdate", "Driver update"), ("dunkel modus", "Dark mode"), ("restart printer bluetooth", "Bluetooth restart")];
        foreach (var (query, first) in close)
        {
            Assert.Empty(engine.Search(query));
            var answer = engine.Find(query);
            Assert.Equal((SearchMatch.Closest, first), (answer.Match, answer.Results[0].Title));
        }
        Assert.Equal(SearchMatch.Found, engine.Find("bluetooth").Match);
        var nothing = engine.Find("xqzt");
        Assert.Equal((SearchMatch.None, 0), (nothing.Match, nothing.Results.Count));
    }

    /// <summary>One of many words is no answer: the closest results match at least half of them.</summary>
    [Fact]
    public void TheClosestMatchHalfTheWords() =>
        Assert.Equal(SearchMatch.None, Engine(Item("Bluetooth restart")).Find("bluetooth coffee machine teapot").Match);

    /// <summary>The words of a reason are no answer by themselves: "pc langsam" showed only why the search index stays on.</summary>
    [Fact]
    public void AReasonIsNotFoundByItsWordsAlone()
    {
        var engine = Engine(new SearchItem(SearchKind.NotIncluded, "Tweaks", "x", "Index off", "Then searching gets slow.", ["wsearch"]));
        Assert.Empty(engine.Search("slow"));
        Assert.Single(engine.Search("wsearch slow"));
    }

    /// <summary>Every registry value the catalog writes is found by its full path, in the spellings of guides, and its tweak is the first result.</summary>
    [Fact]
    public void EveryRegistryValueOfTheCatalogFindsItsTweak()
    {
        var engine = Catalog("en");
        var checkedValues = 0;
        foreach (var tweak in TweakCatalog.Current.Tweaks.Where(t => !t.Hidden))
        {
            foreach (var action in tweak.Actions.OfType<RegistryAction>().Where(a => a.Name.Length > 0 && !a.Path.Contains('{') && !a.Name.Contains('{')))
            {
                var (hive, abbreviation) = action.Hive switch
                {
                    Hive.User => ("HKEY_CURRENT_USER", "HKCU"),
                    Hive.Machine => ("HKEY_LOCAL_MACHINE", "HKLM"),
                    _ => (@"HKEY_USERS\.DEFAULT", @"HKU\.DEFAULT"),
                };
                foreach (var typed in new[] { $@"{hive}\{action.Path}\{action.Name}", $@"{abbreviation}:\{action.Path}\{action.Name}", $"[{hive}\\{action.Path}\\{action.Name}]" })
                {
                    var hits = engine.Search(typed, 50);
                    Assert.True(hits.Any(h => h.ItemId == tweak.Id), $"{typed} does not find {tweak.Id}");
                    Assert.All(hits, h => Assert.Equal(SearchKind.Tweak, h.Kind));
                }
                checkedValues++;
            }
        }
        Assert.True(checkedValues > 200, $"only {checkedValues} values");
    }

    private static readonly SearchItem Mouse = new(SearchKind.Tweak, "Tweaks", "mouse", "Mouse", "", [])
    {
        Registry = [new(Hive.User, @"Control Panel\Mouse", "MouseSpeed"), new(Hive.Machine, @"SYSTEM\CurrentControlSet\Services\{nic}", "PnPCapabilities")],
    };

    [Theory]
    [InlineData(@"HKCU\Control Panel\Mouse\MouseSpeed", SearchMatch.Found)]
    [InlineData(@"hkey_current_user\control panel\mouse\mousespeed", SearchMatch.Found)]
    [InlineData(@"Control Panel\Mouse\MouseSpeed", SearchMatch.Found)]
    [InlineData(@"HKEY_USERS\S-1-5-21-1-2-3-1001\Control Panel\Mouse\MouseSpeed", SearchMatch.Found)]
    [InlineData(@"Computer\HKEY_CURRENT_USER\Control Panel\Mouse", SearchMatch.Found)]
    // The switches of a command line are not part of the path; the value stands after one of them.
    [InlineData("query \"HKCU\\Control Panel\\Mouse\" /v MouseSpeed", SearchMatch.Found)]
    [InlineData("query \"HKCU\\Control Panel\\Mouse\" /v \"MouseSpeed\" /s", SearchMatch.Found)]
    [InlineData(@"HKLM\SYSTEM\ControlSet001\Services\0001\PnPCapabilities", SearchMatch.Found)]
    [InlineData(@"HKCU\Control Panel\Mouse\MouseTrails", SearchMatch.SameRegistryKey)]
    [InlineData("query \"HKCU\\Control Panel\\Mouse\" /v MouseTrails", SearchMatch.SameRegistryKey)]
    // The other hive is another value.
    [InlineData(@"HKLM\Control Panel\Mouse\MouseSpeed", SearchMatch.UnknownRegistryValue)]
    [InlineData(@"HKCU\Control Panel\Desktop\WallPaper", SearchMatch.UnknownRegistryValue)]
    // Without a hive the first key says that it is one; a hive that no tweak writes to is one too.
    [InlineData(@"SOFTWARE\Example\Nobody", SearchMatch.UnknownRegistryValue)]
    [InlineData(@"HKCR\.txt\ShellNew", SearchMatch.UnknownRegistryValue)]
    [InlineData(@"Computer\HKEY_CLASSES_ROOT\.txt", SearchMatch.UnknownRegistryValue)]
    public void ARegistryLocationIsReadAsGuidesWriteIt(string typed, SearchMatch match)
    {
        var answer = Engine(Mouse).Find(typed);
        Assert.Equal(match, answer.Match);
        Assert.Equal(match == SearchMatch.UnknownRegistryValue ? 0 : 1, answer.Results.Count);
    }

    /// <summary>"Tunero does not change this registry value" was the answer to every text with a backslash, a folder's path too.</summary>
    [Theory]
    [InlineData(@"C:\Program Files\Example\Example.exe")]
    [InlineData(@"\\server\share")]
    [InlineData(@"%AppData%\Example")]
    [InlineData(@"\Microsoft\Windows\Example\Task")]
    public void AnotherPathIsNoRegistryValue(string typed) => Assert.Equal((SearchMatch.None, 0), (Engine(Mouse).Find(typed).Match, Engine(Mouse).Find(typed).Results.Count));

    /// <summary>What such a path names is found by its words, as before.</summary>
    [Fact]
    public void AProgramIsFoundByItsPath() =>
        Assert.Equal("Example", Assert.Single(Engine(Item("Example", @"C:\Program Files\Example\Example.exe"), Mouse).Search(@"C:\Program Files\Example\Example.exe")).ItemId);

    /// <summary>A task's path as Task Scheduler shows it leads to the tweak that turns the task off, and to the task.</summary>
    [Fact]
    public void ATaskPathFindsTheTaskAndItsTweak()
    {
        var engine = Catalog("en");
        var tasks = TweakCatalog.Current.Visible.SelectMany(t => t.Actions.OfType<ScheduledTaskAction>().Select(a => (Tweak: t.Id, a.Path))).ToList();
        Assert.True(tasks.Count > 5, $"only {tasks.Count} tasks");
        // Its tweak is found also before the list of tasks was read.
        Assert.All(tasks, t => Assert.Equal([t.Tweak], engine.Search(t.Path).Select(h => h.ItemId)));
        engine.UpdateRuntime(SearchKind.ScheduledTask, tasks.Select(t => new SearchItem(SearchKind.ScheduledTask, "Services", t.Path, t.Path.TrimStart('\\'), "", [t.Path])));
        foreach (var (tweak, path) in tasks)
            foreach (var typed in new[] { path, path.TrimStart('\\'), $"\"{path.ToUpperInvariant()}\"" })
                Assert.Equal([tweak, path], engine.Search(typed).Select(h => h.ItemId));
        // The folder alone lists its tasks.
        Assert.Equal(2, engine.Search(@"\Microsoft\Windows\Customer Experience Improvement Program").Count);
    }

    /// <summary>A value no tweak writes can still have a reason: its name leads there.</summary>
    [Fact]
    public void ARegistryValueLeftOutLeadsToItsReason()
    {
        var hit = Catalog("en").Search(@"HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl\Win32PrioritySeparation")[0];
        Assert.Equal((SearchKind.NotIncluded, "win32PrioritySeparation"), (hit.Kind, hit.ItemId));
    }

    /// <summary>The last part of a path is often an everyday word: ending in "Nobody" it showed tweaks whose text says "nobody".</summary>
    [Fact]
    public void AnUnknownRegistryValueIsNotFoundByAnEverydayWord()
    {
        var engine = Catalog("en");
        foreach (var typed in new[] { @"HKLM\SOFTWARE\Example\Nobody", @"HKLM\SOFTWARE\Example\Start", @"HKLM\SOFTWARE\Example\Enabled" })
            Assert.Equal((SearchMatch.UnknownRegistryValue, 0), (engine.Find(typed).Match, engine.Find(typed).Results.Count));
        // The key of a service no tweak touches leads to the service.
        engine.UpdateRuntime(SearchKind.Service, [new(SearchKind.Service, "Services", "ExampleSvc", "Example of a maker", "", [])]);
        Assert.Equal("ExampleSvc", Assert.Single(engine.Search(@"HKLM\SYSTEM\CurrentControlSet\Services\ExampleSvc")).ItemId);
    }
}
