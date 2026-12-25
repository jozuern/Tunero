using System.Text.RegularExpressions;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Reports;

/// <summary>
/// The second lock of every text that leaves the PC. The first is <see cref="ReportFields"/>: only listed fields get in at
/// all. A listed one can still hold something of the user (a drive renamed after its owner, an error message with a path),
/// so every value passes through here: paths, account and device ids, network and e-mail addresses and the names of this
/// user and this PC are taken out. What goes is replaced as a whole; better a word too many than a part of a path.
/// </summary>
public sealed partial class ReportCleaner
{
    /// <summary>What stands in a log line in place of what was taken out.</summary>
    public const string Path = "<path>", Id = "<id>", Address = "<address>", Name = "<name>";

    private readonly Regex? _names, _inErrors;

    /// <param name="names">Names of the user and the PC, in any spelling Windows gives ("PC\anna"); one under three letters is left alone.</param>
    /// <param name="inErrors">Names of other things on this PC, which only an error text can hold (<see cref="CleanError"/>); an ordinary word among them stays.</param>
    public ReportCleaner(IEnumerable<string?> names, IEnumerable<string?>? inErrors = null)
    {
        _names = AnyOf(Words(names));
        _inErrors = AnyOf(Words(inErrors ?? []).Where(n => !CatalogWords.Value.Contains(n)));
    }

    private static IEnumerable<string> Words(IEnumerable<string?> names) =>
        names.OfType<string>().SelectMany(n => n.Split('\\', '@')).Select(n => n.Trim()).Where(n => n.Length >= 3);

    /// <summary>
    /// The words of the catalog's own targets ("Windows", "System", "Control"). As the label of a drive or the title of a game
    /// they say nothing about the user, and without them an error does not say what it is about.
    /// </summary>
    private static readonly Lazy<HashSet<string>> CatalogWords = new(() =>
        new HashSet<string>(TweakCatalog.Current.Tweaks.SelectMany(t => t.Actions).SelectMany(a => NoLetter().Split(a.TargetKey)), StringComparer.OrdinalIgnoreCase));

    /// <summary>The names the scan read (the account Tunero runs as and the one signed in) and those the caller knows.</summary>
    public static ReportCleaner For(HardwareProfile? profile, IEnumerable<string?> names) =>
        new([.. names, profile?.Elevation?.ProcessUser, profile?.Elevation?.SessionUser]);

    /// <summary>For a log, whose error texts can also name a network, a drive, a power plan or a game: there those names go too.</summary>
    public static ReportCleaner ForLog(HardwareProfile? profile, IEnumerable<string?> names) =>
        new([.. names, profile?.Elevation?.ProcessUser, profile?.Elevation?.SessionUser],
        [
            profile?.Power?.ActiveSchemeName,
            .. profile?.Extras?.Wifi.Select(w => w.Ssid) ?? [],
            .. profile?.Storage?.Volumes.Select(v => v.Label) ?? [],
            .. profile?.Network?.Select(n => n.Name) ?? [],
            .. profile?.Software?.Games.Select(g => g.Name) ?? [],
        ]);

    /// <summary>The names of this account and this PC as Windows gives them.</summary>
    /// <param name="profileFolder">The signed-in user's folder: its name is often the first letters of an e-mail address.</param>
    public static IReadOnlyList<string?> NamesOfThisPc(string? profileFolder) =>
        [Environment.UserName, Environment.MachineName, Environment.UserDomainName, profileFolder is null ? null : System.IO.Path.GetFileName(profileFolder.TrimEnd('\\'))];

    /// <param name="leftOut">What to put in the place of each find ("(left out)"); null: a word that says what it was, for a log.</param>
    /// <param name="version">The field holds a version: four numbers with dots are one, not a network address (one of a home network aside).</param>
    public string Clean(string text, string? leftOut = null, bool version = false)
    {
        // The paths first: anything replaced inside one would leave the rest of it behind.
        text = FilePath().Replace(text, leftOut ?? Path);
        text = Mail().Replace(text, leftOut ?? Address);
        text = DevicePath().Replace(text, leftOut ?? Id);
        text = Sid().Replace(text, leftOut ?? Id);
        text = Guid().Replace(text, leftOut ?? Id);
        text = Mac().Replace(text, leftOut ?? Address);
        text = Ipv6().Replace(text, leftOut ?? Address);
        text = Ipv4().Replace(text, m => version && !HomeNetwork().IsMatch(m.Value) ? m.Value : leftOut ?? Address);
        return _names?.Replace(text, _ => leftOut ?? Name) ?? text;
    }

    /// <summary>
    /// An error message as Windows or .NET wrote it, for a log: what stands in quotation marks is a name of something on this
    /// PC (a file, a service, a key), so it goes as well.
    /// </summary>
    public string CleanError(string message)
    {
        // The paths before the names: a quotation mark inside a path ends no name.
        var text = FilePath().Replace(Unquoted().Replace(message, Name), Path);
        text = Server().Replace(text, m => OwnServer().IsMatch(m.Groups[1].Value) ? m.Value : $"({Address})");
        text = Clean(Quoted().Replace(text, m => m.Value[0] + Name + m.Value[^1]));
        // After the paths: a name replaced inside one would leave the rest of it behind.
        return _inErrors?.Replace(text, Name) ?? text;
    }

    /// <summary>One of the names, ignoring case, with no letter or digit right before or after it: "Tim" leaves "Timeout" readable. The longest first.</summary>
    private static Regex? AnyOf(IEnumerable<string> names)
    {
        var any = string.Join('|', names.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).Select(Regex.Escape));
        return any.Length == 0 ? null : new(@"(?<![\p{L}\p{N}])(?:" + any + @")(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    [GeneratedRegex(@"[^\p{L}]+")]
    private static partial Regex NoLetter();

    // Until 1.8.58 Tunero's own errors named a service, a program or a target without quotation marks, and logs and histories
    // keep them. The name ends where the words after it begin, or with the line.
    [GeneratedRegex(@"(?<=\b(?:Cannot open service|Cannot change start type of|Cannot change the delayed start of|invalid (?:program name|process name|winget id|Chocolatey id|capability name|feature name|search)) )(?![""'<])[^\r\n]+"
        + @"|(?<=\bRegSetValueEx )(?![""'<])[^\r\n]+(?= failed)|(?<=\bCannot open )HK[^\r\n]+(?= for writing)|(?<=\bThe task )(?![""'<])[^\r\n]+(?= runs with a stored password)|(?<=\(rollback failed for )[^\r\n]+(?=; the backup )"
        + @"|^(?![""'<])[^\r\n]+(?= could not be read \(| did not take the value| is not in a Startup folder|: the saved key is unreadable|: a root-level key is|: the stored change cannot|: the app only registers|: another network adapter uses)")]
    private static partial Regex Unquoted();

    // .NET ends the error of a connection with the server it was for: "No such host is known. (proxy.example.com:8080)".
    [GeneratedRegex(@"\(([\p{L}\p{N}_.-]+):\d{1,5}\)")]
    private static partial Regex Server();

    // The servers Tunero asks itself (docs/PRIVACY.md) say nothing about this PC, and without them an error does not say what failed.
    [GeneratedRegex(@"(?:^|\.)(?:delivery\.mp\.microsoft\.com|github\.com|githubusercontent\.com|virustotal\.com|msftconnecttest\.com|firefox-portal-detection\.com)$", RegexOptions.IgnoreCase)]
    private static partial Regex OwnServer();

    [GeneratedRegex(@"^(192\.168|169\.254)\.\d{1,3}\.\d{1,3}$")]
    private static partial Regex HomeNetwork();

    [GeneratedRegex(@"[\p{L}\p{N}._%+-]+@[\p{L}\p{N}-]+(\.[\p{L}\p{N}-]+)+")]
    private static partial Regex Mail();

    // "PCI\VEN_10DE&DEV_2684...", "USB\VID_...", "\\?\DISPLAY#GSM5B7F#...", "\\.\PHYSICALDRIVE0".
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:ACPI|BTH\w*|DISPLAY|HDAUDIO|HID\w*|HTREE|INTELAUDIO|MONITOR|PCI|ROOT|SCSI|STORAGE|SW|SWD|SWC|USB|USBSTOR|UEFI)[\\#][^\s""'<>|\u001D-\u001F]+|\\\\[?.]\\[^\s""'<>|\u001D-\u001F]+", RegexOptions.IgnoreCase)]
    private static partial Regex DevicePath();

    // How a path begins: on another PC ("\\nas\", "//nas/", but not the "//" of a web address), in the long form ("\\?\C:\"), on
    // a drive (one alone, "C:" or "D:\", is no path) or with a variable ("%ProgramFiles(x86)%\").
    private const string PathStart = @"(?:\\\\(?![?.]\\)[^\s\\""'<>|]+\\|(?:(?<![\w:/\\])|(?<=\bfile:))//[^\s/\\""'<>|]+/|\\\\[?.]\\(?:[A-Za-z]:[\\/]|UNC\\|Volume\{)"
        + @"|(?<![\p{L}\p{N}])[A-Za-z]:[\\/](?=[^\s""<>|,;)\u001D-\u001F" + Closing + "]|[" + Closing + @"][\p{L}\p{N}])|%[\w()]+%[\\/])";

    // The rest of the line goes with it: the name of a folder can hold spaces and apostrophes.
    private const string PathRest = @"[^\r\n""<>|\u001D-\u001F]*";

    // Marks around a name, of several languages: what closes in one opens in another.
    private const string Closing = @"'\u2018\u2019\u201C\u201D\u00AB\u00BB\u2039\u203A\u300D\u300F";

    // Right after an opening mark a path ends at the last closing one of the line; before a letter it is an apostrophe ("O'Neil").
    [GeneratedRegex(@"(?<=['\u2018\u2019\u201A\u201C\u201D\u201E\u300C\u300E]|[\u00AB\u00BB\u2039\u203A]\s?)" + PathStart + PathRest + @"(?=\s?[" + Closing + @"](?![\p{L}\p{N}]))|"
        + PathStart + PathRest)]
    private static partial Regex FilePath();

    [GeneratedRegex(@"S-1-\d+(-\d+)+", RegexOptions.IgnoreCase)]
    private static partial Regex Sid();

    [GeneratedRegex(@"\{?[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\}?", RegexOptions.IgnoreCase)]
    private static partial Regex Guid();

    [GeneratedRegex(@"(?<![0-9a-f:-])[0-9a-f]{2}(?:([:-])[0-9a-f]{2})(?:\1[0-9a-f]{2}){4}(?![0-9a-f:-])", RegexOptions.IgnoreCase)]
    private static partial Regex Mac();

    [GeneratedRegex(@"(?<![\w:])(?:(?:[0-9a-f]{1,4}:){1,7}:(?:[0-9a-f]{1,4}(?::[0-9a-f]{1,4})*)?|(?:[0-9a-f]{1,4}:){7}[0-9a-f]{1,4}|::(?:[0-9a-f]{1,4}:)*[0-9a-f]{1,4})(?:%\w+)?(?![\w:])", RegexOptions.IgnoreCase)]
    private static partial Regex Ipv6();

    [GeneratedRegex(@"(?<![\d.])(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)(?![\d.])")]
    private static partial Regex Ipv4();

    // Every mark except " can stand in a name: it reaches to the last one of the line, whatever is quoted in between.
    [GeneratedRegex(@"""[^""\r\n]+""|" + SingleOpen + @"[^\r\n]+['\u2018\u2019](?![\p{L}\p{N}])|" + SingleOpen + @"[^\r\n]+['\u2018\u2019]"
        + @"|[\u201C\u201D\u201E][^\r\n]+[\u201C\u201D]|[\u00AB\u00BB\u2039\u203A][^\r\n]+[\u00AB\u00BB\u2039\u203A]|[\u300C\u300E][^\r\n]+[\u300D\u300F]")]
    private static partial Regex Quoted();

    // After a letter it is an apostrophe ("can't").
    private const string SingleOpen = @"(?<![\p{L}\p{N}])['\u2018\u2019\u201A]";
}
