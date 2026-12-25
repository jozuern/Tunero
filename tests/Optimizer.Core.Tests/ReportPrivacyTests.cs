using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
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
    private static readonly string[] MayLeaveInTheProblemReport = ["Input.Profile.ProbeErrors[Storage]", "Input.History.Error", "Problem.Log"];

    /// <summary>With the names of programs and games allowed.</summary>
    private static readonly string[] MayLeaveWithNames = ["Input.Benchmark.Title", "Input.History.Name"];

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
        return [.. Outputs(filled, "en", names).Select(o => (o.Key, (IReadOnlyList<string>)[.. words.Where(w => o.Value.Contains(w.Value, StringComparison.OrdinalIgnoreCase)).Select(w => w.Key)]))];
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
            filled = filled with { Input = filled.Input with { Names = [$@"{Host}\{User}", User, Host] } };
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
                    new Finding { Id = "A.problemDevices", Kind = FindingKind.Advisor, Status = FindingStatus.Problem, Facts = [new Fact("fact.problemDevice", "Annas Headset")], Params = new Dictionary<string, string> { ["names"] = "Annas Headset", ["count"] = "1" } },
                ],
            },
        };
        foreach (var names in new[] { false, true })
            foreach (var (format, text) in Outputs(sample, "en", names))
                Assert.False(text.Contains("Annas", StringComparison.Ordinal), $"{format}: {text}");
        Assert.Contains("Samsung SSD 990 PRO 2TB", ReportMarkdown.Write(ReportBuilder.Build(sample.Input, new ReportOptions("en"))), StringComparison.Ordinal);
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
