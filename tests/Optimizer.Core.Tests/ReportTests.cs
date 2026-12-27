using System.Globalization;
using System.Text.RegularExpressions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Measure;
using Optimizer.Core.Reports;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>What a report says and how its files are built; what may be in them is tested in <see cref="ReportPrivacyTests"/>.</summary>
public sealed partial class ReportTests
{
    private static readonly string[] PcNames = ["nvidiaDesktop", "gamingLaptop", "olderPc", "familyPc", "homeEdition"];

    private static Report Build(ReportInput input, string lang = "en", bool names = false) => ReportBuilder.Build(input, new ReportOptions(lang, names));

    private static ReportInput Empty => ReportSamples.Input() with { Findings = [], Ignored = [], Changes = [], History = [], Benchmark = null, Unreadable = [] };

    private static Finding Problem(string id, params (string, string)[] values) => new()
    {
        Id = id, Kind = FindingKinds.FromId(id), Status = FindingStatus.Problem, Impact = 3, Params = values.ToDictionary(v => v.Item1, v => v.Item2),
    };

    // ---------------- Results ----------------

    /// <summary>The page about overlays has one step per program: the one that runs here, not the first of the list.</summary>
    [Theory]
    [InlineData("NVIDIA App / GeForce Experience", "**NVIDIA App:** Settings")]
    [InlineData("OBS Studio, Discord", "**Discord:** User Settings")]
    [InlineData("MSI Afterburner / RTSS", "Close capture and monitoring programs")]
    public void AStepPerProgramIsTheOneOfTheProgramThatRuns(string running, string step)
    {
        var item = Assert.Single(Assert.Single(Build(Empty with { Findings = [Problem(ReportBuilder.Work.StepPerProgram, ("overlays", running)) with { Status = FindingStatus.Info }] }).Groups).Items);
        Assert.StartsWith(step, item.Step, StringComparison.Ordinal);
    }

    [Fact]
    public void ProblemsComeFirstWithTheirFirstStepAndAPageToReadOn()
    {
        var report = Build(ReportSamples.Input("olderPc"));
        Assert.Equal([ReportGroupKind.Problems, ReportGroupKind.Notes, ReportGroupKind.Unknown], report.Groups.Select(g => g.Kind));
        Assert.All(report.Groups[0].Items, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Step), item.Title);
            Assert.Equal("First step", item.StepTitle);
            Assert.StartsWith("https://tunero.dev/checks/", item.Page.Value, StringComparison.Ordinal);
            Assert.NotNull(item.Rating);
        });
        Assert.All(report.Groups[2].Items, item => Assert.Null(item.Step));
    }

    /// <summary>Every page, in both languages and for a problem and a note: a step where the page has one, and never the page's own building blocks.</summary>
    [Fact]
    public void EveryPageGivesAFirstStepWithoutLeftoversOfThePage()
    {
        foreach (var lang in DocStore.Languages)
        {
            var problems = DocStore.Ids.Where(id => CheckId().IsMatch(id)).Select(id => Problem(id)).ToList();
            var text = ReportMarkdown.Write(Build(Empty with { Findings = [.. problems, .. problems.Select(p => p with { Status = FindingStatus.Info })] }, lang));
            Assert.DoesNotContain("{{", Regex.Replace(text, @"\{\{\w+\}\}", ""), StringComparison.Ordinal);
            Assert.DoesNotContain(":::", text, StringComparison.Ordinal);
            Assert.DoesNotMatch(@"\[\d+\]", text);
            // These name a button of the window, which a report does not have.
            Assert.DoesNotContain("Open page above", text, StringComparison.Ordinal);
            Assert.DoesNotContain("oben „Seite öffnen“", text, StringComparison.Ordinal);
            Assert.DoesNotContain("in this app", text, StringComparison.Ordinal);
        }
    }

    [GeneratedRegex(@"^[AFGP]\d*\.[^.]+$")]
    private static partial Regex CheckId();

    [Fact]
    public void TheFirstStepIsTheFirstOfTheListWithItsLines()
    {
        Assert.Equal("Do this in Windows.", ReportBuilder.Work.FirstStep("Before you start.\n\n1. Do this [2]\n   in Windows.\n1. Then that."));
        Assert.Equal("Only text over two lines.", ReportBuilder.Work.FirstStep("Only text\nover two lines [1].\n\nMore."));
        Assert.Equal("", ReportBuilder.Work.FirstStep(""));
        // The key alone would not say what it is for.
        Assert.Equal("Look for the key at **aka.ms/myrecoverykey**. Restart into the BIOS.", ReportBuilder.Work.FirstStep("1. Look for the key at **aka.ms/myrecoverykey**.\n1. Restart into the BIOS.\n1. More."));
    }

    [Fact]
    public void AResultTuneroCanFixSaysSo()
    {
        var result = Problem("F9.powerSaver");
        Assert.DoesNotContain("**Fix**", Build(Empty with { Findings = [result] }).Groups[0].Items[0].Step, StringComparison.Ordinal);
        Assert.Contains("**Fix**", Build(Empty with { Findings = [result], CanFix = f => f.Id == "F9.powerSaver" }).Groups[0].Items[0].Step, StringComparison.Ordinal);
    }

    [Fact]
    public void AProtectionResultHasNoRating()
    {
        var item = Build(Empty with { Findings = [Problem("P.rescue") with { Impact = null }, Problem("A.xmp") with { Impact = 0 }] }).Groups[0].Items;
        Assert.All(item, i => Assert.Null(i.Rating));
    }

    [Fact]
    public void WhatCouldNotBeCheckedIsNoProblemAndNoPass()
    {
        var findings = new[] { Problem("A.xmp") with { Status = FindingStatus.Unknown }, Problem("F13.lowRam") with { Status = FindingStatus.Ok }, Problem("F6.turbo") with { Status = FindingStatus.Unsupported } };
        var report = Build(Empty with { Findings = findings });
        Assert.Equal("No problems found.", report.Verdict);
        Assert.Contains("Checks passed: 1, could not be checked: 1.", report.Score, StringComparison.Ordinal);
        Assert.Contains("in 1 checks", ReportBuilder.Card(Empty with { Findings = findings }, new ReportOptions("en")).Found.Label, StringComparison.Ordinal);
    }

    /// <summary>A result about a folder: its drive stands in the title, and nothing where not even that is left.</summary>
    [Theory]
    [InlineData(@"E:\OBS-Recordings", ": E:")]
    [InlineData(@"\\nas\recordings", null)]
    [InlineData("Some Game", ": Some Game")]
    public void ATitleNeverEndsWithLeftOut(string subject, string? end)
    {
        var finding = Problem("F12.gamesOnHdd") with { Subject = subject };
        string Title(string? about) => ReportBuilder.Build(Empty with { Findings = [finding with { Subject = about }] }, new ReportOptions("en", ProgramNames: true)).Groups[0].Items[0].Title;
        Assert.Equal(Title(null) + end, Title(subject));
    }

    // ---------------- Changes ----------------

    [Fact]
    public void ChangesAreListedByDayWithTheLatestFirst()
    {
        var days = Build(ReportSamples.Input()).Days;
        Assert.Equal(days.Select(d => d.Day).OrderDescending(), days.Select(d => d.Day));
        Assert.Equal(new DateOnly(2026, 9, 30), days[0].Day);
        var all = days.SelectMany(d => d.Changes).ToList();
        Assert.Contains(all, c => c.What == "Applied: Game Mode on" && c.Detail is { Length: > 0 });
        Assert.Contains(all, c => c.What == "Applied: Windows default: Game Mode on" && c.Detail is null);
        Assert.Contains(all, c => c.What == "Undone: Game Mode on");
        Assert.Contains(all, c => c.What == "Not applied: Fast Startup off");
        Assert.Contains(all, c => c.What.StartsWith("Cleaned up, 3 GB freed: Windows temporary files", StringComparison.Ordinal) && c.Undo == "The deleted files do not come back.");
        Assert.Contains(all, c => c.What == "Program uninstalled: ..." || c.What == "A program was uninstalled.");
        // Older than what the list promises, and the change that is on is there once: as the change, not as its line in the history.
        Assert.DoesNotContain(days, d => d.Day < new DateOnly(2026, 7, 1));
        Assert.Single(all, c => c.What == "Applied: Game Mode on");
    }

    [Fact]
    public void AChangeThatIsOnIsListedHoweverOldItIs()
    {
        var report = Build(Empty with { Changes = [ReportSamples.Change("gpu.gameMode", 400)] });
        Assert.Single(report.Days);
        Assert.Equal("1 change by Tunero is on.", report.ChangesOn);
        Assert.NotEmpty(report.Undo);
    }

    /// <summary>A change somebody turned back and leaves that way is not on: no number counts it, and its line says what became of it.</summary>
    [Fact]
    public void AChangeLeftTurnedBackIsNotOnAnyMore()
    {
        var left = ReportSamples.Change("gpu.gameMode", 2);
        left.LeftAt = ReportSamples.At(1);
        var input = Empty with { Changes = [left, ReportSamples.Change("power.fastStartupOff", 2)] };
        var report = Build(input);
        Assert.Equal("1 change by Tunero is on.", report.ChangesOn);
        Assert.Single(report.Active);
        var lines = Assert.Single(report.Days).Changes.Select(c => c.What).ToList();
        Assert.Contains("Applied, changed back since: Game Mode on", lines);
        Assert.Contains("Applied: Fast Startup off", lines);
        Assert.NotEmpty(Build(input with { Changes = [left] }).Undo);
        Assert.Equal("1", ReportBuilder.Card(input, new ReportOptions("en")).Changed.Value);

        var problem = ProblemReport.Write(input, ReportSamples.Problem(), "en").Split('\n');
        Assert.Contains(problem, l => l.Contains("(gpu.gameMode)", StringComparison.Ordinal) && l.Contains("changed back since", StringComparison.Ordinal));
        Assert.DoesNotContain(problem, l => l.Contains("(power.fastStartupOff)", StringComparison.Ordinal) && l.Contains("changed back since", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutChangesThereIsNothingToUndo()
    {
        var report = Build(Empty);
        Assert.Empty(report.Undo);
        Assert.Empty(report.Days);
        Assert.Equal("No change by Tunero is on.", report.ChangesOn);
        Assert.DoesNotContain(report.UndoTitle, ReportHtml.Write(report), StringComparison.Ordinal);
    }

    [Fact]
    public void EqualLinesOfADayAreCounted()
    {
        var report = Build(Empty with { Changes = [ReportSamples.Change("nobody.knows.one", 2), ReportSamples.Change("nobody.knows.two", 2)] });
        Assert.Equal("Applied: A change by another version of Tunero (2 times)", Assert.Single(Assert.Single(report.Days).Changes).What);
        // The id of a change nobody knows can hold a name.
        Assert.DoesNotContain("nobody.knows", ReportHtml.Write(report), StringComparison.Ordinal);
    }

    // ---------------- Hardware and benchmark ----------------

    [Fact]
    public void TheHardwareFitsInTenLinesOrSo()
    {
        foreach (var pc in PcNames)
            Assert.InRange(Build(ReportSamples.Input(pc)).Hardware.Count, 6, 12);
        Assert.Single(Build(Empty with { Profile = new HardwareProfile { Os = TestData.Os() } }).Hardware);
    }

    [Theory]
    [InlineData(100, 110, "B is 9.")]
    [InlineData(110, 100, "slower")]
    [InlineData(100, 100.05, "No measurable difference")]
    public void TheBenchmarkSaysOnlyWhatTheRunsProve(double before, double after, string expected)
    {
        var input = ReportSamples.Input() with { Benchmark = ReportSamples.Benchmark(before, after) };
        Assert.Contains(expected, Build(input).Benchmark.Result, StringComparison.Ordinal);
        var card = ReportBuilder.Card(input, new ReportOptions("en"));
        Assert.Contains(expected, card.Measured!.Result, StringComparison.Ordinal);
        Assert.Equal(expected.StartsWith("No", StringComparison.Ordinal), card.Measured.Change is null);
    }

    /// <summary>The report says that nothing was measured; the picture leaves the box out, which stood there empty.</summary>
    [Fact]
    public void WithoutABenchmarkTheReportSaysSoAndThePictureHasNoBoxForIt()
    {
        var report = Build(Empty);
        Assert.Empty(report.Benchmark.Lines);
        Assert.Contains("No benchmark", report.Benchmark.Result, StringComparison.Ordinal);
        var card = ReportBuilder.Card(Empty, new ReportOptions("en"));
        Assert.Null(card.Measured);
        Assert.DoesNotContain("Benchmark", card.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("measured", card.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Null(card.Freed);
        Assert.Equal("0", card.Changed.Value);
    }

    [Fact]
    public void OneSetOfRunsIsNoComparison()
    {
        var both = ReportSamples.Benchmark(100, 110);
        var input = ReportSamples.Input() with { Benchmark = both with { Sets = [both.Sets[0]], After = null } };
        Assert.Equal("One set of runs, nothing to compare it with.", Build(input).Benchmark.Result);
        Assert.All(ReportBuilder.Card(input, new ReportOptions("en")).Measured!.Rows, r => Assert.Null(r.B));
    }

    // ---------------- The files ----------------

    /// <summary>One file that loads nothing and runs nothing, with real headings in order and the reader's language.</summary>
    [Fact]
    public void TheWebPageStandsAloneAndRunsNothing()
    {
        foreach (var lang in DocStore.Languages)
            foreach (var pc in PcNames)
            {
                var html = ReportHtml.Write(Build(ReportSamples.Input(pc), lang, names: true));
                Assert.StartsWith("<!DOCTYPE html>\n<html lang=\"" + lang + "\">", html, StringComparison.Ordinal);
                Assert.Contains("default-src 'none'; style-src 'unsafe-inline'", html, StringComparison.Ordinal);
                Assert.DoesNotMatch(new Regex(@"<(script|link|img|iframe|object|embed|video|audio|source|svg|form|input|base)\b|\son\w+\s*=|javascript:|@import|url\(|\ssrc\s*=", RegexOptions.IgnoreCase), html);
                Assert.All(Regex.Matches(html, "href=\"([^\"]*)\"").Select(m => m.Groups[1].Value), a => Assert.StartsWith("https://", a, StringComparison.Ordinal));
                Assert.Contains("@media print", html, StringComparison.Ordinal);
                Assert.Contains("prefers-color-scheme:dark", html, StringComparison.Ordinal);
                var levels = Regex.Matches(html, "<h([1-6])>").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
                Assert.Equal(1, levels.Count(l => l == 1));
                Assert.Equal(1, levels[0]);
                Assert.All(levels.Zip(levels.Skip(1)), pair => Assert.True(pair.Second <= pair.First + 1, $"h{pair.First} is followed by h{pair.Second}"));
                foreach (var tag in new[] { "main", "section", "article", "dl", "dt", "dd", "ul", "li", "p", "header", "footer", "strong", "code", "a", "h2", "h3" })
                    Assert.Equal(Regex.Matches(html, $@"<{tag}[\s>]").Count, Regex.Matches(html, $"</{tag}>").Count);
            }
    }

    /// <summary>A name from the PC stays text: no tag, no bold, no link comes out of a monitor's name.</summary>
    [Fact]
    public void ANameIsNeverMarkup()
    {
        var name = "<script>alert(1)</script> **x** `y` [z](https://evil.example/\"onload=\u202E";
        var input = Empty with { Findings = [Problem("F1.refresh", ("display", name)) with { Facts = [new Fact("fact.display", name)] }] };
        var html = ReportHtml.Write(Build(input));
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<strong>x</strong>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<code>y</code>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("\u202E", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt; **x** `y` [z](", html, StringComparison.Ordinal);
        Assert.Contains(@"\<script>alert(1)\</script> \*\*x\*\* \`y\` \[z](", ReportMarkdown.Write(Build(input)), StringComparison.Ordinal);
        Assert.DoesNotContain(html, c => c is >= '\uE000' and < '\uE080');
    }

    [Fact]
    public void TheShortTextIsShortAndPlain()
    {
        foreach (var lang in DocStore.Languages)
            foreach (var pc in PcNames)
            {
                var text = ReportShort.Write(Build(ReportSamples.Input(pc), lang));
                Assert.InRange(text.Split('\n').Length, 12, 30);
                Assert.DoesNotContain("**", text, StringComparison.Ordinal);
                Assert.Contains("https://tunero.dev", text, StringComparison.Ordinal);
            }
    }

    /// <summary>"English" in the window is a report in English, numbers included, whatever the window has.</summary>
    [Fact]
    public void TheLanguageOfTheReportIsItsOwn()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Contains("A 100.6, B 110.6", ReportShort.Write(Build(ReportSamples.Input(), "en")), StringComparison.Ordinal);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var german = ReportShort.Write(Build(ReportSamples.Input(), "de"));
            Assert.Contains("A 100,6, B 110,6", german, StringComparison.Ordinal);
            Assert.Contains("Probleme gefunden", german, StringComparison.Ordinal);
            Assert.Equal("en-US", CultureInfo.CurrentCulture.Name);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    // ---------------- The problem report and the log ----------------

    [Fact]
    public void TheProblemReportHasWhatAHelperNeeds()
    {
        var text = ProblemReport.Write(ReportSamples.Input() with { Profile = ReportSamples.Input().Profile with { ProbeErrors = new Dictionary<string, string> { ["Storage"] = "no answer within 60 s" } } }, ReportSamples.Problem(), "en");
        foreach (var part in new[]
                 {
                     "Tunero: 2.0.0", "F1.refresh [Problem, impact 5]", "Storage: no answer within 60 s", "Game Mode on (gpu.gameMode), applied 2026-09-30 with Tunero 2.0.0", "was 1, written 0",
                     "Not applied: Fast Startup off (power.fastStartupOff) [Failed]: Access is denied.", "power.fastStartupOff: Damaged", "System.IO.IOException", "The device is not ready.", "app: started {version: 2.0.0}",
                     "Administrator rights: yes", "Tunero does not send this file.",
                 })
            Assert.Contains(part, text, StringComparison.Ordinal);
        Assert.Contains("startup.runkey.*", text, StringComparison.Ordinal);
    }

    /// <summary>The scan's own word for a part that has not answered is English, and no failure.</summary>
    [Theory]
    [InlineData("en", "Storage: still being read")]
    [InlineData("de", "Storage: wird noch gelesen")]
    public void TheProblemReportNamesWhatIsStillBeingRead(string lang, string line)
    {
        var pc = ReportSamples.Input().Profile with
        {
            StillReading = new HashSet<string> { "Storage" }, ProbeErrors = new Dictionary<string, string> { ["Storage"] = "still being read", ["USB devices"] = "no answer within 60 s" },
        };
        var text = ProblemReport.Write(ReportSamples.Input() with { Profile = pc }, ReportSamples.Problem(), lang);
        Assert.Contains(line, text, StringComparison.Ordinal);
        Assert.Contains("USB devices: no answer within 60 s", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A change built on this PC has an id that holds a name: the report says which kind it is, by the ids the program really
    /// makes. A damaged backup has nothing but its file's name.
    /// </summary>
    [Fact]
    public void AChangeBuiltOnThisPcIsNamedByItsKind()
    {
        var device = new MsiDevice(@"PCI\VEN_10DE&DEV_2684\4&1", "Helper Device", "gpu", null, null, null);
        var ids = new Dictionary<string, string>
        {
            [ReportSamples.HelperTool.Id] = "startup.runkey",
            [Optimizer.Core.Startup.StartupTweaks.ServiceChangeId("HelperSvc", enabled: false)] = "startup.service",
            [Optimizer.Core.Services.ServiceManager.ChangeId("HelperSvc")] = "service.change",
            [Optimizer.Core.Tools.ProgramPriority.Tweak("helper.exe", Optimizer.Core.Tools.CpuPriority.High, lowIo: false).Id] = "priority.change",
            [Optimizer.Core.Tools.ProgramPriority.RemoveTweak("helper.exe").Id] = "priority.change",
            [Optimizer.Core.Tools.OptionalFeatureAction.TweakId("Helper-Feature", enabled: true)] = "feature.change",
            ["capability.on.helper"] = "capability.change",
            [DeviceTweaks.MsiMode(device).Id] = "device.msiMode",
            [DeviceTweaks.NvidiaGameId("helper.exe")] = "nvidia.gameMaxPerformance",
            ["something.else.helper"] = "?",
        };
        var input = Empty with { Unreadable = [.. ids.Keys.Select(id => new UnreadableBackup($@"D:\Data\backups\{id}.json.damaged", "damaged"))] };
        var text = ProblemReport.Write(input, ReportSamples.Problem(), "en");
        Assert.All(ids, i => Assert.Contains(i.Value == "?" ? "- ?: Damaged" : $"- {i.Value}.*: Damaged", text, StringComparison.Ordinal));
        Assert.DoesNotContain("helper", text, StringComparison.OrdinalIgnoreCase);
        // A page a record names is only believed when it is one.
        var records = new ChangeRecord { Time = ReportSamples.At(1), Tweak = "x.helper", Page = "service.change", Result = HistoryResult.Failed };
        text = ProblemReport.Write(Empty with { History = [records, records with { Page = "helper" }] }, ReportSamples.Problem(), "en");
        Assert.Contains("(service.change.*) [Failed]", text, StringComparison.Ordinal);
        Assert.Contains("(?) [Failed]", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNamesOfTheScanPartsAreThoseOfTheScanner()
    {
        // A name written out where a part is read would be missing in the list, and its error in the report.
        var hardware = Path.Combine(RepoPaths.Root, "src", "Optimizer.Core", "Hardware");
        string[] files = [Path.Combine(hardware, "HardwareScanner.cs"), Path.Combine(hardware, "Probes", "ExtrasProbe.cs"), Path.Combine(hardware, "Probes", "ProtectionProbe.cs")];
        Assert.All(files, f => Assert.Contains("ScanPart.", File.ReadAllText(f), StringComparison.Ordinal));
        Assert.All(files, f => Assert.DoesNotMatch(@"\b(Run|Part|Once|Read)(<[^(]+>)?\(""", File.ReadAllText(f)));
        Assert.Contains(ScanPart.UnusualAutostart, ScanPart.All);
        Assert.Contains(ScanPart.Cpu, ScanPart.All);
    }

    private static SharedLog Shared => new(new ReportCleaner(["Anna"]), ["Overview"]);

    private static LogEntry Last(string source) => Log.Newest(e => e.Source == source, 1)[0];

    [Fact]
    public void AMessageKeepsItsOwnWordsNumbersAndKnownIds()
    {
        var (name, page, tweak, count) = ("Some Program", "Overview", "gpu.gameMode", 7);
        Log.Info("sharedlogone", $"applied {tweak} on {page} for {name}: {count} values, {TimeSpan.FromSeconds(3)}");
        Assert.Equal("applied gpu.gameMode on Overview for <name>: 7 values, 00:00:03", Shared.Message(Last("sharedlogone")));
        // The log itself keeps everything.
        Assert.Contains("Some Program", Last("sharedlogone").Message, StringComparison.Ordinal);
        Log.Info("sharedlogone", "written in the code");
        Assert.Equal("written in the code", Shared.Message(Last("sharedlogone")));
        Log.Info("sharedlogone", name);
        Assert.Equal("<name>", Shared.Message(Last("sharedlogone")));
        Log.Info("sharedlogone", count > 3 ? "many" : "few");
        Assert.Equal("many", Shared.Message(Last("sharedlogone")));
    }

    [Fact]
    public void AnErrorKeepsItsReasonWithoutNames()
    {
        var ex = new IOException(@"Could not open 'Family photos' in D:\Pictures\2024, Anna is using it.");
        Log.Warn("sharedlogtwo", $"copy failed: {ex.Message}");
        Assert.Equal("copy failed: Could not open '<name>' in <path>", Shared.Message(Last("sharedlogtwo")));
        Log.Error("sharedlogtwo", "copy failed", ex);
        Assert.Contains("type: System.IO.IOException, Message: \"Could not open '<name>' in <path>\"", Shared.Line(Last("sharedlogtwo")), StringComparison.Ordinal);
    }

    /// <summary>
    /// A name can hold an apostrophe or a quotation mark of its own, which looks like the end of the quote around it. Nothing
    /// of the name may stay; where it is not clear where the name ends, the words up to the last mark of the line go with it.
    /// </summary>
    [Theory]
    [InlineData(@"Access to the path 'C:\Users\Sean O'Neil\Documents\report.html' is denied.", "Access to the path '<name>' is denied.")]
    [InlineData(@"Access to the path 'D:\James' files\report.html' is denied.", "Access to the path '<name>' is denied.")]
    [InlineData(@"cannot open D:\Anna's files\report.html", "cannot open <path>")]
    [InlineData(@"cannot open D:\James' files\report.html", "cannot open <path>")]
    [InlineData(@"cannot open D:\Anna's 'new' files\report.html", "cannot open <path>")]
    [InlineData(@"cannot open D:\'90s music\report.html", "cannot open <path>")]
    [InlineData("cannot open D:\\Anna\u2019s files\\report.html", "cannot open <path>")]
    [InlineData("cannot open C:/Users/Sean O'Neil/report.html", "cannot open <path>")]
    [InlineData(@"cannot open %ProgramFiles(x86)%\Anna's files\report.html", "cannot open <path>")]
    [InlineData(@"cannot open \\nas\Anna's files\report.html", "cannot open <path>")]
    [InlineData(@"cannot open '\\nas\Anna's files\report.html': no answer", "cannot open '<name>': no answer")]
    [InlineData("cannot open //nas/Anna's files/report.html", "cannot open <path>")]
    [InlineData("cannot open file://nas/Anna's files/report.html", "cannot open file:<path>")]
    [InlineData("cannot open https://tunero.dev/x now", "cannot open https://tunero.dev/x now")]
    [InlineData(@"cannot open \\?\C:\Users\Sean O'Neil\report.html", "cannot open <path>")]
    [InlineData(@"cannot open '\\?\UNC\nas\Anna's files\report.html'.", "cannot open '<name>'.")]
    [InlineData(@"Could not copy 'C:\Sean O'Neil\a' to 'D:\Anna's files\b'.", "Could not copy '<name>'.")]
    [InlineData(@"Could not copy C:\Sean O'Neil\a to D:\Anna's files\b", "Could not copy <path>")]
    [InlineData("Could not copy \"C:\\Sean O'Neil\\a\" to \"D:\\Anna's files\\b\".", "Could not copy \"<name>\" to \"<name>\".")]
    [InlineData("\u201EC:\\Sean O'Neil\\a\u201C ist gesperrt", "\u201E<name>\u201C ist gesperrt")]
    [InlineData("\u201CC:\\Sean O\u2019Neil\\a\u201D is locked", "\u201C<name>\u201D is locked")]
    [InlineData("\u2018C:\\Sean O\u2019Neil\\a\u2019 is locked", "\u2018<name>\u2019 is locked")]
    [InlineData("\u00AB\u00A0C:\\Sean O'Neil\\a\u00A0\u00BB est ouvert", "\u00AB<name>\u00BB est ouvert")]
    [InlineData("\u00BBC:\\Sean O'Neil\\a\u00AB ist gesperrt", "\u00BB<name>\u00AB ist gesperrt")]
    [InlineData("\u300CC:\\Sean O'Neil\\a\u300D x", "\u300C<name>\u300D x")]
    [InlineData("'Tom Clancy's Rainbow Six Siege' did not start", "'<name>' did not start")]
    [InlineData("it can't open 'James' files' now", "it can't open '<name>' now")]
    [InlineData("\u2018Tom Clancy\u2019s Rainbow Six Siege\u2019 did not start", "\u2018<name>\u2019 did not start")]
    [InlineData("\u201EAlbum \u201CAnna\u201D 2\u201C fehlt", "\u201E<name>\u201C fehlt")]
    [InlineData(@"the drive 'C:\' is full, it isn't yours", "the drive '<name>' is full, it isn't yours")]
    [InlineData("two lines of 'Anna's files'\r\nand 'James'", "two lines of '<name>'\r\nand '<name>'")]
    // .NET names the server a connection failed to: a company's proxy goes, the servers Tunero asks itself say what did not work.
    [InlineData("No such host is known. (proxy.firma.local:8080)", "No such host is known. (<address>)")]
    [InlineData("Connection refused (nas-anna:3128)", "Connection refused (<address>)")]
    [InlineData("Connection refused (10.0.0.5:8080)", "Connection refused (<address>)")]
    [InlineData("No such host is known. (fe3.delivery.mp.microsoft.com:443)", "No such host is known. (fe3.delivery.mp.microsoft.com:443)")]
    [InlineData("No such host is known. (api.github.com:443)", "No such host is known. (api.github.com:443)")]
    [InlineData("No such host is known. (notgithub.com:443)", "No such host is known. (<address>)")]
    public void ANameWithAnApostropheGoesAsAWhole(string error, string expected) => Assert.Equal(expected, new ReportCleaner([]).CleanError(error));

    /// <summary>The same for a path in a text that is no error (the name of a file in a fact), where words in quotation marks stay.</summary>
    [Theory]
    [InlineData(@"C:\Users\Sean O'Neil\report.html", "<path>")]
    [InlineData(@"'C:\Users\Sean O'Neil\report.html' is 'new'", "'<path>'")]
    [InlineData(@"\\nas\Anna's files", "<path>")]
    [InlineData(@"C:\Users\anna@mail.example\USB\my files\report.html", "<path>")]
    [InlineData("Tom Clancy's Rainbow Six Siege, 'C:' and 'D:\\'", "Tom Clancy's Rainbow Six Siege, 'C:' and 'D:\\'")]
    public void APathWithAnApostropheGoesAsAWhole(string text, string expected) => Assert.Equal(expected, new ReportCleaner([]).Clean(text));

    [Fact]
    public void ALineOfAnOlderVersionOrAChangedOneIsLeftOut()
    {
        var entry = new LogEntry(DateTimeOffset.Now, LogLevel.Warning, "scan", "Some Program failed", null);
        Assert.Equal("<text>", Shared.Message(entry));
        Assert.Equal("<text>", Shared.Message(entry with { Inserted = [0, 500, 0] }));
        Assert.Equal("<text>", Shared.Message(entry with { Inserted = [5, -2, 0] }));
        Assert.Contains("<text>: ", Shared.Line(entry with { Source = "Anna's PC", Inserted = [] }), StringComparison.Ordinal);
        Assert.EndsWith("Some Program failed", Shared.Line(entry with { Inserted = [], Data = "not json" }), StringComparison.Ordinal);
    }

    [Fact]
    public void EarlierSessionsGiveTheirWarningsAndErrors()
    {
        var folder = Directory.CreateTempSubdirectory("tunero-logs-").FullName;
        try
        {
            static string Line(LogLevel level, string text) => System.Text.Json.JsonSerializer.Serialize(new LogEntry(ReportSamples.At(1), level, "scan", text, null) { Inserted = [] });
            var current = Path.Combine(folder, "session-20260930-100000-3.jsonl");
            File.WriteAllLines(Path.Combine(folder, "session-20260928-100000-1.jsonl"), [Line(LogLevel.Info, "started")]);
            File.WriteAllLines(Path.Combine(folder, "session-20260929-100000-2.jsonl"), [Line(LogLevel.Info, "started"), "broken {", Line(LogLevel.Error, "one"), Line(LogLevel.Warning, "two")]);
            File.WriteAllLines(current, [Line(LogLevel.Error, "now")]);
            var session = Assert.Single(OlderLogs.Read(folder, current));
            Assert.Equal(["one", "two"], session.Problems.Select(p => p.Message));
            Assert.Empty(session.Problems[0].Inserted!);
            Assert.Empty(OlderLogs.Read(Path.Combine(folder, "missing"), null));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---------------- Cleaning ----------------

    [Theory]
    [InlineData("Timeout of Tim on TIM's PC", "Timeout of <name> on <name>'s PC")]
    [InlineData(@"C: 120 GB, D:\ 1 TB", @"C: 120 GB, D:\ 1 TB")]
    [InlineData("Driver 32.0.15.7680, build 26300.7000", "Driver 32.0.15.7680, build 26300.7000")]
    [InlineData("at 14:03:11, 2560 x 1440 at 60 Hz", "at 14:03:11, 2560 x 1440 at 60 Hz")]
    [InlineData("NVIDIA GeForce RTX 5080: PCIe 5.0 x16", "NVIDIA GeForce RTX 5080: PCIe 5.0 x16")]
    [InlineData("HKLM\\SOFTWARE\\Microsoft", "HKLM\\SOFTWARE\\Microsoft")]
    public void WhatIsNotPersonalStays(string text, string expected) => Assert.Equal(expected, new ReportCleaner(["PC-7\\Tim", "ab"]).Clean(text));
}
