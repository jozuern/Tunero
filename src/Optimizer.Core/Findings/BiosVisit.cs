using System.Text;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Findings;

/// <summary>One setting of the next visit to the BIOS.</summary>
/// <param name="Setting">Its name in findings.json and bios.json ("xmp", "secureBoot"); "update" is a new BIOS version.</param>
/// <param name="Path">Where this board has it, with the value to choose; empty where no source names it.</param>
/// <param name="Unchecked">The path comes from another series of the maker.</param>
/// <param name="Optional">Only notes ask for it, no problem, and no game needs it (<see cref="ForGames"/>).</param>
/// <param name="Results">The results that ask for it, by <see cref="Finding.Key"/>.</param>
/// <param name="LookKey">The label that says what to look for where the path is not known.</param>
public sealed record BiosVisitLine(string Setting, string Path, bool Unchecked, bool Optional, IReadOnlyList<string> Results, string LookKey)
{
    /// <summary>
    /// Only a note about game access asks for it: some games do not start without it. That was called "optional" here while
    /// the same page said that a game needs it.
    /// </summary>
    public bool ForGames { get; init; }

    /// <summary>What stands in brackets behind the title: whether it can be left out; null when a problem asks for it.</summary>
    public string? NoteKey => ForGames ? "bios.forGames" : Optional ? "bios.optional" : null;

    /// <summary>The path already ends in the value ("SVM Mode = Enabled").</summary>
    public bool PathNamesValue => Path.Contains(" = ", StringComparison.Ordinal);

    public string Title(Labels labels, string lang) => labels.Get(lang, "bios." + Setting);

    /// <summary>What to choose, or without a path what to look for, in words; empty when the path says it.</summary>
    public string Value(Labels labels, string lang) => PathNamesValue ? "" : labels.Get(lang, Path.Length > 0 ? $"bios.{Setting}.value" : LookKey);
}

/// <summary>
/// Everything the open results need in the BIOS, for one visit: each setting once, with the place this board has it and the
/// value to choose. Built from the guide (Catalog/Data/findings.json, "bios") and the menus (bios.json); reads nothing itself.
/// </summary>
/// <param name="Lines">In the order to work through: a new version first, because it can set the others back.</param>
/// <param name="AfterConversion">
/// Settings that turn off the old start mode while the Windows drive still uses MBR: Windows would not start any more, so
/// they are no part of the list until the drive is converted.
/// </param>
public sealed record BiosVisit(IReadOnlyList<BiosVisitLine> Lines, IReadOnlyList<string> AfterConversion)
{
    public static readonly BiosVisit None = new([], []);

    /// <summary>Every name findings.json can use, in the order of the list.</summary>
    public static readonly IReadOnlyList<string> Settings =
        ["update", "csm", "secureBoot", "tpm", "virtualization", "iommu", "xmp", "memoryClock", "rebar", "pcieSpeed", "graphicsMemory"];

    /// <summary>They end the start from a drive with MBR (Secure Boot and Resizable BAR need the old start mode off).</summary>
    private static readonly string[] NeedGpt = ["csm", "secureBoot", "rebar"];

    /// <summary>The game access result names every part the anti-cheats can ask for; only those that are off are for the list.</summary>
    private static readonly Dictionary<string, string> AccessValues = new(StringComparer.Ordinal)
    {
        ["csm"] = "missing_uefi", ["secureBoot"] = "missing_secureBoot", ["tpm"] = "missing_tpm2", ["iommu"] = "missing_iommu", ["virtualization"] = "virtualizationStep",
    };

    public bool IsEmpty => Lines.Count == 0 && AfterConversion.Count == 0;

    /// <param name="open">The results the reader sees as open: not ignored, not hidden by the profile.</param>
    public static BiosVisit For(IEnumerable<Finding> open, HardwareProfile profile, CatalogData catalog)
    {
        var wanted = open.SelectMany(f => Of(f, catalog.Guide).Select(setting => (Setting: setting, Finding: f))).ToList();
        if (wanted.Count == 0) return None;
        var mbr = profile.Firmware?.StartsFromMbr == true;
        var lines = new List<BiosVisitLine>();
        var later = new List<string>();
        foreach (var setting in Settings)
        {
            var asked = wanted.Where(w => w.Setting == setting).Select(w => w.Finding).ToList();
            if (asked.Count == 0) continue;
            if (mbr && NeedGpt.Contains(setting))
            {
                later.Add(setting);
                continue;
            }
            var menu = MenuOf(setting, asked, profile, catalog);
            var onlyNotes = asked.All(f => f.Status != FindingStatus.Problem);
            var forGames = onlyNotes && asked.Any(f => f.Kind == FindingKind.GameAccess);
            lines.Add(new BiosVisitLine(setting, menu?.Path ?? "", menu is { Verified: false }, onlyNotes && !forGames,
                asked.Select(f => f.Key).ToList(), LookKey(setting, asked)) { ForGames = forGames });
        }
        return new BiosVisit(lines, later);
    }

    /// <summary>What one result needs in the BIOS; empty for every other result.</summary>
    public static IReadOnlyList<string> Of(Finding finding, FindingGuide guide) =>
        guide.For(finding)?.Next?.Bios is not { } settings ? []
        : settings.Where(s => finding.Kind != FindingKind.GameAccess || !AccessValues.TryGetValue(s, out var value) || IsSet(finding, value)).ToList();

    private static bool IsSet(Finding finding, string name) => finding.Params.TryGetValue(name, out var value) && value.Length > 0;

    /// <summary>The check's own path where it has one (its page shows the same), else the board's.</summary>
    private static BiosMenu? MenuOf(string setting, List<Finding> asked, HardwareProfile profile, CatalogData catalog) =>
        setting is "xmp" or "rebar" && asked.Select(f => f.Params.GetValueOrDefault("menuPath", "")).FirstOrDefault(path => path.Length > 0) is { } own
            ? new BiosMenu { Path = own, Verified = !asked.Any(f => IsSet(f, "menuUnverified")) }
            : setting is "xmp" or "rebar" ? null : CommonParams.Menu(profile, catalog, setting);

    /// <summary>The memory clock has another name and rule on each socket, and most laptops have no memory profile at all.</summary>
    private static string LookKey(string setting, List<Finding> asked) =>
        $"bios.{setting}.look" + (setting == "memoryClock" && asked.Any(f => IsSet(f, "am4")) ? ".am4"
            : setting == "xmp" && asked.Any(f => f.Variant == "laptop") ? ".laptop" : "");

    /// <summary>
    /// The list as plain text, to take along: the app is not there in the BIOS. Names the board, the settings and the notes
    /// under the list, nothing else of this PC.
    /// </summary>
    /// <param name="values">The PC's common values (<see cref="CommonParams.For"/>).</param>
    public string Text(IReadOnlyDictionary<string, string> values, Labels labels, string lang)
    {
        var board = values.GetValueOrDefault(CommonParams.Board, "");
        var sb = new StringBuilder();
        sb.AppendLine(board.Length > 0 ? Format(labels, lang, "bios.list.titleBoard", board) : labels.Get(lang, "bios.list.title"));
        if (OpenKey(values, labels, lang) is { Length: > 0 } key) sb.AppendLine(key);
        sb.AppendLine();
        var number = 0;
        foreach (var line in Lines)
        {
            sb.Append(++number).Append(". ").Append(line.Title(labels, lang)).AppendLine(line.NoteKey is { } note ? $" ({labels.Get(lang, note)})" : "");
            if (line.Path.Length > 0) sb.Append("   ").AppendLine(line.Path);
            if (line.Value(labels, lang) is { Length: > 0 } value) sb.Append("   ").AppendLine(value);
            if (line.Unchecked) sb.Append("   ").AppendLine(labels.Get(lang, "bios.unchecked"));
        }
        foreach (var note in Notes(values, labels, lang)) sb.AppendLine().AppendLine(note);
        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    private static string Format(Labels labels, string lang, string key, string value) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, labels.Get(lang, key), value);

    /// <summary>"Press Del or F2 during the start to open the BIOS."; empty where no manual names the key.</summary>
    public static string OpenKey(IReadOnlyDictionary<string, string> values, Labels labels, string lang) =>
        values.GetValueOrDefault(CommonParams.BiosKey, "") is { Length: > 0 } key ? Format(labels, lang, "bios.openKey", labels.Value(lang, key)) : "";

    /// <summary>What to know before the visit, each once: the wait for the conversion, the recovery key, and the way back.</summary>
    public IReadOnlyList<string> Notes(IReadOnlyDictionary<string, string> values, Labels labels, string lang)
    {
        bool Set(string name) => values.GetValueOrDefault(name, "").Length > 0;
        var notes = new List<string>();
        if (AfterConversion.Count > 0)
            notes.Add(Format(labels, lang, "bios.note.mbr", string.Join(", ", AfterConversion.Select(s => labels.Get(lang, "bios." + s)))));
        if (Lines.Count == 0) return notes;
        if (Lines.Count > 1 && Lines[0].Setting == "update") notes.Add(labels.Get(lang, "bios.note.updateFirst"));
        if (KeyNote(values, labels, lang) is { Length: > 0 } key) notes.Add(key);
        notes.Add(labels.Get(lang, Set(CommonParams.Laptop) ? "bios.note.wayBackLaptop" : "bios.note.wayBack"));
        return notes;
    }

    /// <summary>What to do about the recovery key before the BIOS is changed; empty when the Windows drive is not encrypted.</summary>
    public static string KeyNote(IReadOnlyDictionary<string, string> values, Labels labels, string lang)
    {
        bool Set(string name) => values.GetValueOrDefault(name, "").Length > 0;
        if (!Set(CommonParams.Encrypted) && !Set(CommonParams.EncryptionUnknown)) return "";
        return labels.Get(lang, Set(CommonParams.Encrypted) ? "bios.note.key" : "bios.note.keyUnknown")
            + (Set(CommonParams.BitLockerPage) ? " " + labels.Get(lang, "bios.note.keyPause") : "");
    }
}
