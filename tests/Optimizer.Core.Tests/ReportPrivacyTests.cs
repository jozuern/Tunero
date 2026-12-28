using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Reports;
using Optimizer.TestSupport;

namespace Optimizer.Core.Tests;

/// <summary>
/// What may leave the PC. Two proofs over every format (HTML, Markdown, the short text, the picture's words, the problem
/// report): a word in every text field of every input comes out only from the fields on the list below, and something
/// personal in every field, the listed ones included, never comes out at all.
/// </summary>
public sealed partial class ReportPrivacyTests
{
    private sealed record Everything
    {
        public required ReportInput Input { get; init; }
        public required ProblemInput Problem { get; init; }
    }

    private static Everything Sample(string pc) => new() { Input = ReportSamples.Input(pc), Problem = ReportSamples.Problem() };

    private static readonly string[] PcNames = ["nvidiaDesktop", "gamingLaptop", "olderPc", "familyPc"];

    public static TheoryData<string> Pcs => new(PcNames);

    /// <summary>All texts Tunero can hand over, with what the HTML escapes turned back so a search finds it.</summary>
    private static Dictionary<string, string> Outputs(Everything all, string lang, bool programNames)
    {
        var options = new ReportOptions(lang, programNames);
        var report = ReportBuilder.Build(all.Input, options);
        var html = ReportHtml.Write(report);
        var markdown = ReportMarkdown.Write(report);
        return new Dictionary<string, string>
        {
            ["HTML"] = html, ["HTML as text"] = WebUtility.HtmlDecode(Tag().Replace(html, "")), ["Markdown"] = markdown, ["Markdown as text"] = markdown.Replace("\\", ""),
            ["Short"] = ReportShort.Write(report), ["Picture"] = ReportBuilder.Card(all.Input, options).Text, ["Problem"] = ProblemReport.Write(all.Input, all.Problem, lang),
        };
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    /// <summary>Texts that say what a thing is and not what is in it: without them the checks and changes would not be recognized.</summary>
    private static readonly string[] Structure =
    [
        "Input.Findings.Id", "Input.Findings.Facts.LabelKey", "Input.Findings.Variant", "Input.Ignored.Id", "Input.Changes.TweakId", "Input.Changes.Entries.TargetKey", "Input.Changes.Definition",
        "Input.History.Tweak", "Input.History.Page", "Input.History.Areas", "Input.History.Fix", "Input.Goal", "Input.Benchmark.Sets.OldSide", "Input.Unreadable.File",
    ];

    /// <summary>
    /// The sample with one probe that failed and <paramref name="logged"/> in the log of this session and of an earlier one. The
    /// lines come from the log itself: which part of a message was filled in is noted there, and a line changed afterwards
    /// says nothing about that.
    /// </summary>
    private static Everything Arranged(string pc, string logged)
    {
        var sample = Sample(pc);
        var lines = Logged(logged);
        return sample with
        {
            Input = sample.Input with { Profile = sample.Input.Profile with { ProbeErrors = new Dictionary<string, string> { ["Storage"] = "failed" } } },
            Problem = sample.Problem with { Log = lines, Older = [new OlderLogs.Session(ReportSamples.At(1), lines)] },
        };
    }

    /// <summary>The only fields of the scan, the changes, the history and the runs whose text comes out, for each a reason to be there.</summary>
    private static readonly string[] MayLeave =
    [
        // The parts of the PC: what a helper asks first.
        "Input.Profile.Cpu.Name", "Input.Profile.Gpus.Name", "Input.Profile.Gpus.DriverVersion", "Input.Profile.Displays.FriendlyName",
        "Input.Profile.Storage.Disks.Model", "Input.Profile.Firmware.BiosVersion", "Input.Profile.Firmware.BoardManufacturer", "Input.Profile.Firmware.BoardProduct",
        "Input.Profile.Os.DisplayVersion", "Input.Profile.System.Manufacturer", "Input.Profile.System.Family",
        .. OnlySometimes,
    ];

    /// <summary>The model when the maker names no family, and what differs between the runs; the filled samples have neither.</summary>
    private static string[] OnlySometimes =>
    [
        "Input.Profile.System.Model",
        "Input.Benchmark.Sets.Runs.Context.GraphicsCard", "Input.Benchmark.Sets.Runs.Context.GraphicsDriver", "Input.Benchmark.Sets.Runs.Context.Windows",
    ];

    /// <summary>And in the problem report: why something failed, without paths, quoted names and ids.</summary>
    private static readonly string[] MayLeaveInTheProblemReport = ["Input.Profile.ProbeErrors[Storage]", "Input.History.Error", "Input.History.Failures.Reason", "Problem.Log"];

    /// <summary>With the names of programs and games allowed.</summary>
    private static readonly string[] MayLeaveWithNames = ["Input.Benchmark.Title", "Input.History.Name", "Input.History.Subject"];

    [Theory]
    [MemberData(nameof(Pcs))]
    public void OnlyTheListedFieldsComeOut(string pc)
    {
        foreach (var names in new[] { false, true })
            foreach (var (format, fields) in FieldsThatComeOut(pc, names))
            {
                var allowed = MayLeave.Concat(format == "Problem" ? MayLeaveInTheProblemReport : names ? MayLeaveWithNames : []).ToHashSet();
                var found = fields.Where(p => !allowed.Contains(p)).ToList();
                Assert.True(found.Count == 0, $"{format}, names {names}: these fields are not on the list and came out: {string.Join(", ", found)}");
            }
    }

    /// <summary>The list holds nothing that never comes out, and the test above does look at texts that hold the fields.</summary>
    [Fact]
    public void EveryListedFieldDoesComeOut()
    {
        var found = PcNames.SelectMany(pc => new[] { false, true }.SelectMany(names => FieldsThatComeOut(pc, names))).SelectMany(f => f.Fields).ToHashSet();
        Assert.Equal([], MayLeave.Concat(MayLeaveInTheProblemReport).Concat(MayLeaveWithNames).Except(OnlySometimes).Except(found));
    }

    /// <summary>And each action once more as versions before the failures per target wrote it: the filler leaves no list empty, so it makes none of those.</summary>
    private static Everything WithOlderRecords(Everything all) =>
        all with { Input = all.Input with { History = [.. all.Input.History, .. all.Input.History.OfType<ActionRecord>().Select(r => r with { Failures = null })] } };

    private static List<(string Format, IReadOnlyList<string> Fields)> FieldsThatComeOut(string pc, bool names)
    {
        // A harmless word per field, so nothing removes it: what comes out shows which fields are read.
        var words = new Dictionary<string, string>();
        string Word(string path)
        {
            if (!words.TryGetValue(path, out var word)) words[path] = word = "Zq" + string.Concat(words.Count.ToString("0000", CultureInfo.InvariantCulture).Select(c => (char)('a' + c - '0'))) + "x";
            return word;
        }
        var sample = Arranged(pc, Word("Problem.Log"));
        // The results keep their own values here: which of them may leave is a list of its own, tested below.
        var filled = TextFiller.Fill(sample, (path, old) => Structure.Contains(path) || path.StartsWith("Input.Findings.", StringComparison.Ordinal) || path.StartsWith("Problem.", StringComparison.Ordinal) ? old : Word(path));
        return [.. Outputs(WithOlderRecords(filled), "en", names).Select(o => (o.Key, (IReadOnlyList<string>)[.. words.Where(w => o.Value.Contains(w.Value, StringComparison.OrdinalIgnoreCase)).Select(w => w.Key)]))];
    }

    /// <summary>The same for the values of the results: a fact, a page value or a subject comes out only by its rule in <see cref="ReportFields"/>.</summary>
    [Theory]
    [MemberData(nameof(Pcs))]
    public void OnlyTheListedValuesOfAResultComeOut(string pc)
    {
        var sample = Sample(pc);
        var known = ReportFields.Params.Keys.Where(k => !k.Contains(':')).ToList();
        var findings = sample.Input.Findings.Select((f, i) => f with
        {
            // Each state, so also the texts for a problem are written.
            Status = i % 2 == 0 ? FindingStatus.Problem : FindingStatus.Info, Subject = "Zsubjectx", InstanceKey = "Zinstancex", Contents = "Zcontentsx",
            Facts = [.. ReportFields.Facts.Keys.Select(k => new Fact("fact." + k, $"Zfact{Letters(k)}x")), new Fact("fact.notListed", "Zfactunknownx"), new Fact("fact.gpu", "Zpersonalx") { Personal = true }],
            Params = known.Append("notListed").ToDictionary(k => k, k => $"Zparam{Letters(k)}x"),
        }).ToList();
        var filled = sample with { Input = sample.Input with { Findings = findings, Ignored = findings } };
        foreach (var names in new[] { false, true })
        {
            var allowed = ReportFields.Facts.Where(f => Leaves(f.Value, names)).Select(f => $"zfact{Letters(f.Key)}x")
                .Concat(ReportFields.Params.Where(p => Leaves(p.Value, names)).Select(p => $"zparam{Letters(p.Key[(p.Key.IndexOf(':') + 1)..])}x")).ToHashSet();
            if (names) allowed.Add("zsubjectx");
            foreach (var (format, text) in Outputs(filled, "en", names))
            {
                var found = Marked().Matches(text).Select(m => m.Value.ToLowerInvariant()).Distinct().Where(m => !(allowed.Contains(m) && !(format == "Problem" && m == "zsubjectx"))).ToList();
                Assert.True(found.Count == 0, $"{format}, names {names}: {string.Join(", ", found)}");
            }
        }

        static bool Leaves(FieldRule rule, bool names) => rule is FieldRule.Shown or FieldRule.Version || rule == FieldRule.Program && names;
        static string Letters(string key) => string.Concat(key.Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant();
    }

    [GeneratedRegex("Z(?:fact|param|subject|instance|contents|personal)[a-z0-9]*x", RegexOptions.IgnoreCase)]
    private static partial Regex Marked();

    // Made-up values in the form of the real ones.
    private const string User = "Poisonanna", Host = "GIFTRECHNER", Network = "Annas Funknetz";

    public static TheoryData<string, string[]> Personal => new()
    {
        { $@"C:\Users\{User}\AppData\Local\Temp\secretfile.txt", [User, @"\Users\", "secretfile"] },
        { @"\\giftserver\annashare\folder", ["giftserver", "annashare"] },
        { $@"{Host}\{User}", [User, Host] },
        { User.ToLowerInvariant(), [User] },
        { $"opened by {User}, on {Host}.", [User, Host] },
        { "S-1-5-21-1111111111-2222222222-3333333333-1001", ["S-1-5-21", "1111111111", "3333333333"] },
        { "AA:BB:CC:DD:EE:01", ["AA:BB", "DD:EE"] },
        { "aa-bb-cc-dd-ee-01", ["aa-bb", "dd-ee"] },
        { "192.168.178.23", ["192.168", "178.23"] },
        { "fe80::1c2d:3e4f:5a6b:7c8d", ["fe80", "3e4f"] },
        { "2a02:810d:1234:5678:9abc:def0:1234:5678", ["2a02", "9abc"] },
        { "{0f8fad5b-d9cb-469f-a165-70867728950e}", ["0f8fad5b", "70867728950e"] },
        { @"PCI\VEN_10DE&DEV_2684&SUBSYS_889D1043\4&2283F625&0&0019", ["2283F625", "889D1043"] },
        { @"USBSTOR\DISK&VEN_SANDISK\4C530001231120115142&0", ["4C530001231120115142"] },
        { @"\\?\DISPLAY#GSM5B7F#5&1a2b3c4d&0&UID256#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}", ["1a2b3c4d", "UID256", "e6f07b5f"] },
        { "poison.anna@mail.example", ["poison.anna", "mail.example"] },
    };

    /// <summary>One thing in every field at once, also in the listed ones and in ids, and in the middle of a sentence.</summary>
    [Theory]
    [MemberData(nameof(Personal))]
    public void NothingPersonalComesOutOfAnyField(string poison, string[] traces)
    {
        foreach (var pc in new[] { "nvidiaDesktop", "gamingLaptop" })
        foreach (var (keepStructure, shape) in new[] { (true, "{0}"), (true, "Part {0}, new"), (false, "{0}") })
        {
            var sample = Arranged(pc, string.Format(CultureInfo.InvariantCulture, shape, poison));
            var filled = TextFiller.Fill(sample, (path, old) =>
                keepStructure && Structure.Contains(path) || path is "Input.Findings.Id" or "Input.Findings.Facts.LabelKey" or "Input.Ignored.Id" or "Input.Goal" || path.StartsWith("Problem.", StringComparison.Ordinal) ? old
                : string.Format(CultureInfo.InvariantCulture, shape, poison));
            filled = WithOlderRecords(filled with { Input = filled.Input with { Names = [$@"{Host}\{User}", User, Host] } });
            foreach (var lang in DocStore.Languages)
            foreach (var names in new[] { false, true })
            foreach (var (format, text) in Outputs(filled, lang, names))
                foreach (var trace in traces)
                {
                    var at = text.IndexOf(trace, StringComparison.OrdinalIgnoreCase);
                    Assert.True(at < 0, at < 0 ? "" : $"{format}, {lang}, names {names}, {pc}: '{trace}' came out: ...{text[Math.Max(0, at - 120)..Math.Min(text.Length, at + 80)]}...");
                }
        }
    }

    /// <summary>The names of a network, a power plan, a drive and a connected device are the user's words and look like any other: only their fields can keep them in.</summary>
    [Fact]
    public void NamesTheUserGaveStayOut()
    {
        var sample = Sample("gamingLaptop");
        var profile = sample.Input.Profile;
        var disk = profile.Storage!.Disks[0] with { FriendlyName = "Annas Platte", Model = "Samsung SSD 990 PRO 2TB" };
        sample = sample with
        {
            Input = sample.Input with
            {
                Profile = profile with
                {
                    Power = profile.Power! with { ActiveSchemeName = "Annas Plan" },
                    Storage = profile.Storage with { Disks = [disk], Volumes = [profile.Storage.Volumes[0] with { Label = "Annas Daten" }] },
                },
                Findings =
                [
                    new Finding { Id = "F25.wifiBand", Kind = FindingKind.Finding, Status = FindingStatus.Problem, Impact = 2, Facts = [new Fact("fact.wifiNetwork", Network)], Params = new Dictionary<string, string> { ["ssid"] = Network } },
                    new Finding { Id = "A.systemHdd", Kind = FindingKind.Advisor, Status = FindingStatus.Problem, Impact = 3, Subject = "Annas Platte", Facts = [new Fact("fact.disk", FactValues.Disk("Annas Platte", DiskMedia.Hdd, DiskBus.Sata))], Params = new Dictionary<string, string> { ["disk"] = "Annas Platte" } },
                    new Finding { Id = "A.storageErrors", Kind = FindingKind.Advisor, Status = FindingStatus.Problem, Variant = "timeouts", Impact = 3, Subject = "Annas Platte (C:, D:)", Params = new Dictionary<string, string> { ["disk"] = "Annas Platte (C:, D:)", ["count"] = "3" } },
                    new Finding { Id = "A.problemDevices", Kind = FindingKind.Advisor, Status = FindingStatus.Problem, Facts = [new Fact("fact.problemDevice", "Annas Headset")], Params = new Dictionary<string, string> { ["names"] = "Annas Headset", ["count"] = "1" } },
                ],
            },
        };
        foreach (var names in new[] { false, true })
            foreach (var (format, text) in Outputs(sample, "en", names))
                Assert.False(text.Contains("Annas", StringComparison.Ordinal), $"{format}: {text}");
        var report = ReportMarkdown.Write(ReportBuilder.Build(sample.Input, new ReportOptions("en")));
        Assert.Contains("Samsung SSD 990 PRO 2TB", report, StringComparison.Ordinal);
        // With its letters the drive is still a part the scan read: the result says which one it is about.
        Assert.Contains("Drive errors: Samsung SSD 990 PRO 2TB (C:, D:)", report, StringComparison.Ordinal);
    }

    [Fact]
    public void ProgramsAndGamesAreNamedOnlyWhenAllowed()
    {
        var input = ReportSamples.Input();
        string Text(bool names) => string.Concat(Outputs(new Everything { Input = input, Problem = ReportSamples.Problem() }, "en", names).Where(o => o.Key != "Problem").Select(o => o.Value));
        foreach (var name in new[] { "Helper Tool", "Some Program", "Example Game" })
        {
            Assert.DoesNotContain(name, Text(false), StringComparison.Ordinal);
            Assert.Contains(name, Text(true), StringComparison.Ordinal);
        }
        // Never in the problem report, and the user's own name for a set of runs never anywhere.
        Assert.DoesNotContain("Helper Tool", ProblemReport.Write(input, ReportSamples.Problem(), "en"), StringComparison.Ordinal);
        Assert.DoesNotContain("My own name", Text(true), StringComparison.Ordinal);
        // The id of such a change holds the name too.
        Assert.DoesNotContain("helper-tool", ProblemReport.Write(input, ReportSamples.Problem(), "en"), StringComparison.Ordinal);
    }

    private static string HistoryLines(params HistoryRecord[] records)
    {
        var text = ProblemReport.Write(ReportSamples.Input() with { Changes = [], Unreadable = [], History = records }, ReportSamples.Problem(), "en");
        var start = text.IndexOf("Undone or failed", StringComparison.Ordinal);
        return text[start..text.IndexOf("\n\n", start, StringComparison.Ordinal)];
    }

    /// <summary>A failed change or undo says why, and a target only when it is one of the catalog: every other one holds the name of a program, a service or a task.</summary>
    [Fact]
    public void AFailedChangeSaysWhyAndNotOfWhichProgram()
    {
        var (gameMode, tool) = (Tweaks.TweakCatalog.Current.Get("gpu.gameMode")!, ReportSamples.HelperTool);
        var text = HistoryLines(
            new ChangeRecord { Time = ReportSamples.At(1), Tweak = tool.Id, Page = tool.DocId, Subject = "Helper Tool", Result = HistoryResult.Failed, Error = "x", Failures = [new("The key is locked.", tool.Actions[0].TargetKey)] },
            new UndoRecord { Time = ReportSamples.At(2), Tweak = gameMode.Id, Result = HistoryResult.Failed, Error = "x", Failures = [new("Access is denied.", gameMode.Actions[0].TargetKey), new("The backup file could not be updated.")] });
        Assert.Contains("[Failed]: The key is locked.", text, StringComparison.Ordinal);
        Assert.Contains($"[Failed]: {gameMode.Actions[0].TargetKey}: Access is denied.; The backup file could not be updated.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Helper", text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The records and logs of versions that wrote the target and the reason as one text.</summary>
    [Theory]
    [InlineData(false, "Cannot change start type of Helper Tool", "Cannot change start type of <name>")]
    [InlineData(false, "Access is denied. (rollback failed for run:HKCU:Helper Tool, service:Helper; the backup is kept, use Undo)", "Access is denied. (rollback failed for <name>; the backup is kept, use Undo)")]
    [InlineData(false, "reg:user:software\\helper tool\\x could not be read (Access is denied.); nothing was changed.", "<name> could not be read (Access is denied.); nothing was changed.")]
    [InlineData(true, @"HKCU\...\Run\Helper Tool: Access is denied.", "Access is denied.")]
    [InlineData(true, @"Service HelperSvc (start type): Cannot open service HelperSvc", "Cannot open service <name>")]
    [InlineData(true, "Scheduled task \\Helper\\Update: x; NVIDIA profile of helper.exe: The parameter is incorrect.", "The parameter is incorrect.")]
    public void AnOlderRecordLosesTheNameAndKeepsTheReason(bool undo, string error, string expected)
    {
        var tool = ReportSamples.HelperTool;
        HistoryRecord record = undo ? new UndoRecord { Time = ReportSamples.At(1), Tweak = tool.Id, Page = tool.DocId, Subject = "Helper Tool", Result = HistoryResult.Failed, Error = error }
            : new ChangeRecord { Time = ReportSamples.At(1), Tweak = tool.Id, Page = tool.DocId, Subject = "Helper Tool", Result = HistoryResult.Failed, Error = error };
        var text = HistoryLines(record);
        Assert.Contains($"[Failed]: {expected}\n", text + "\n", StringComparison.Ordinal);
        Assert.DoesNotContain("Helper", text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What Tunero's own errors name stands in quotation marks, which is how a report finds it.</summary>
    [Fact]
    public void OwnErrorsPutNamesInQuotationMarks()
    {
        var cleaner = new ReportCleaner([]);
        var errors = new[]
        {
            Assert.ThrowsAny<Exception>(() => Tools.ProgramPriority.RemoveTweak(@"Helper\Tool.exe")),
            Assert.ThrowsAny<Exception>(() => Apps.Winget.PinArguments("add", "Helper Tool")),
            Assert.ThrowsAny<Exception>(() => Apps.Chocolatey.UpgradeArguments("Helper Tool")),
        };
        Assert.All(errors, e => Assert.DoesNotContain("Helper", cleaner.CleanError(e.Message), StringComparison.Ordinal));
        Assert.All(errors, e => Assert.Contains("\"Helper", e.Message, StringComparison.Ordinal));
        // The service manager itself is not asked here: only how its errors are written.
        var api = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "Optimizer.Core", "Platform", "SystemApi.cs"));
        Assert.Contains("Cannot open service \\\"{name}", api, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\$""[^""]*Cannot [a-z ]+\{name\}", api);
    }

    /// <summary>
    /// The label many PC makers give C: is "Windows", and there is a game called "Control": such a name is taken out of an error
    /// text as every other, but the catalog's own places and the words of the program stay readable.
    /// </summary>
    [Fact]
    public void OrdinaryWordsStayAlthoughADriveOrAGameHasThatName()
    {
        var sample = Sample("nvidiaDesktop");
        var profile = sample.Input.Profile;
        profile = profile with
        {
            Storage = profile.Storage! with { Volumes = [profile.Storage.Volumes[0] with { Label = "Windows" }, profile.Storage.Volumes[0] with { Label = "Annas Daten" }] },
            ProbeErrors = new Dictionary<string, string> { ["Storage"] = "Windows did not answer for Annas Daten" },
        };
        var trace = new LogEntry(ReportSamples.At(0), LogLevel.Error, "app", "Windows was asked", """{"type":"System.IO.IOException","Message":"Annas Daten is full","StackTrace":"   at System.Windows.Threading.Dispatcher.Run()"}""") { Inserted = [] };
        var text = ProblemReport.Write(sample.Input with { Profile = profile }, sample.Problem with { Log = [trace] }, "en");
        var target = Tweaks.TweakCatalog.Current.Get("gpu.gameMode")!.Actions[0].TargetKey;
        Assert.Contains(target + ": was 1", text, StringComparison.Ordinal);
        Assert.Contains("app: Windows was asked", text, StringComparison.Ordinal);
        Assert.Contains("System.Windows.Threading.Dispatcher.Run()", text, StringComparison.Ordinal);
        Assert.Contains("Message: \"<name> is full\"", text, StringComparison.Ordinal);
        Assert.Contains("Storage: Windows did not answer for <name>", text, StringComparison.Ordinal);
    }

    /// <summary>A version of four numbers looks like a network address; one of a home network is still taken out.</summary>
    [Theory]
    [InlineData("F15.amdChipset", "fact.chipsetPackage", "AMD Chipset Software 7.01.08.129", "AMD Chipset Software 7.01.08.129")]
    [InlineData("G.access", "fact.pawnIo", "2.0.1.0", "2.0.1.0")]
    [InlineData("A.gpuResets", "fact.gpuDriverInstalled", "NVIDIA GeForce RTX 4070 32.0.15.6094, 2026-09-01", "NVIDIA GeForce RTX 4070 32.0.15.6094, 2026-09-01")]
    [InlineData("F15.amdChipset", "fact.chipsetPackage", "AMD Chipset Software 192.168.178.23", "AMD Chipset Software (left out)")]
    [InlineData("F15.amdChipset", "fact.board", "Board 7.01.08.129", "Board (left out)")]
    public void AVersionIsNoAddress(string id, string fact, string value, string expected)
    {
        var gate = new ReportGate(null, new ReportCleaner([]), "en", programNames: false);
        var finding = gate.Of(new Finding { Id = id, Kind = FindingKinds.FromId(id), Status = FindingStatus.Info, Facts = [new Fact(fact, value)] });
        Assert.Equal(expected, ReportMarkup.Plain(Assert.Single(finding.Facts).Value));
    }

    /// <summary>The same in a page's own sentence ("Install 2.10.0.14 or newer") and, when names are allowed, in the name of a program that ends with its version.</summary>
    [Fact]
    public void AVersionStaysInASentenceAndInAProgramsName()
    {
        var gate = new ReportGate(null, new ReportCleaner([]), "en", programNames: true);
        var finding = gate.Of(new Finding
        {
            Id = "A.knownFaults", Kind = FindingKind.Advisor, Status = FindingStatus.Problem, Params = new Dictionary<string, string> { ["target"] = "2.10.0.14" },
            Facts = [new Fact("fact.installedBefore", "Some Program 7.1.8.129, 2026-09-01")],
        });
        Assert.Equal("2.10.0.14", ReportMarkup.Plain(finding.Params["target"]));
        Assert.Equal("Some Program 7.1.8.129, 2026-09-01", ReportMarkup.Plain(Assert.Single(finding.Facts).Value));
        Assert.Equal("Some Program 7.1.8.129", ReportMarkup.Plain(gate.Program("Some Program 7.1.8.129")!));
        Assert.DoesNotContain("192.168", gate.Program("Some Program 192.168.178.23"), StringComparison.Ordinal);
    }

    /// <summary>Lines as the program writes them, with <paramref name="value"/> filled in as a name, an error text and data.</summary>
    private static IReadOnlyList<LogEntry> Logged(string value)
    {
        var mark = "reporttest" + string.Concat(Guid.NewGuid().ToString("N").Where(char.IsAsciiLetter));
        Log.Info(mark, $"opened {value}");
        Log.Warn(mark, $"could not read: {new IOException(value).Message}", new { value, count = 3 });
        Log.Error(mark, "failed", new IOException($"Could not find file '{value}'."));
        Log.Info(mark, value);
        return [.. Log.Snapshot(Log.MaxEntries).Where(e => e.Source == mark)];
    }

    // ---------------- Every field needs a decision ----------------

    /// <summary>A label without a decision here would silently be missing from every report, or worse, be thought safe.</summary>
    [Fact]
    public void EveryFactHasARule()
    {
        var facts = Labels.Current.Keys("en").Where(k => k.StartsWith("fact.", StringComparison.Ordinal)).Select(k => k["fact.".Length..]).ToList();
        Assert.True(facts.Count > 150);
        var missing = facts.Where(f => !ReportFields.Facts.ContainsKey(f)).ToList();
        Assert.True(missing.Count == 0, $"Decide in ReportFields.Facts what a report does with: {string.Join(", ", missing)}");
    }

    [Fact]
    public void EveryValueOfAFindingPageHasARule()
    {
        var used = DocStore.Ids.Where(id => id.Length > 2 && (char.IsAsciiDigit(id[1]) || id[1] == '.') && "AFGP".Contains(id[0]))
            .SelectMany(id => DocStore.Languages.Select(lang => DocStore.Get(id, lang)).OfType<DocPage>())
            .SelectMany(page => page.Sections.Select(s => s.Body).Append(page.Title).Append(page.OtherTitles).SelectMany(t => Placeholder().Matches(t).Select(m => m.Groups[1].Value))).Distinct().ToList();
        Assert.True(used.Count > 40);
        var missing = used.Where(name => !ReportFields.Params.ContainsKey(name) && !ReportFields.Params.Keys.Any(k => k.EndsWith(":" + name, StringComparison.Ordinal))).ToList();
        Assert.True(missing.Count == 0, $"Decide in ReportFields.Params what a report does with: {string.Join(", ", missing)}");
    }

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex Placeholder();
}
