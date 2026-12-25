using System.Text.RegularExpressions;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;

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

    private readonly IReadOnlyList<Regex> _names;

    /// <param name="names">Names of the user and the PC, in any spelling Windows gives ("PC\anna"); one under three letters is left alone.</param>
    public ReportCleaner(IEnumerable<string?> names) =>
        _names = [.. names.OfType<string>().SelectMany(n => n.Split('\\', '@')).Select(n => n.Trim()).Where(n => n.Length >= 3)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).Select(WholeWord)];

    /// <summary>The names the scan read (the account Tunero runs as and the one signed in) and those the caller knows.</summary>
    public static ReportCleaner For(HardwareProfile? profile, IEnumerable<string?> names) =>
        new([.. names, profile?.Elevation?.ProcessUser, profile?.Elevation?.SessionUser]);

    /// <summary>For a log, whose messages can also name a network, a drive, a power plan or a game: those names too.</summary>
    public static ReportCleaner ForLog(HardwareProfile? profile, IEnumerable<string?> names) =>
        For(profile,
        [
            .. names, profile?.Power?.ActiveSchemeName,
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
    /// <param name="version">The field holds a version: a value that is only numbers and dots is one, not a network address (one of a home network aside).</param>
    public string Clean(string text, string? leftOut = null, bool version = false)
    {
        if (version && DottedNumber().IsMatch(text) && !HomeNetwork().IsMatch(text)) return text;
        text = Mail().Replace(text, leftOut ?? Address);
        text = DevicePath().Replace(text, leftOut ?? Id);
        text = SharePath().Replace(text, leftOut ?? Path);
        text = LocalPath().Replace(text, leftOut ?? Path);
        text = Sid().Replace(text, leftOut ?? Id);
        text = Guid().Replace(text, leftOut ?? Id);
        text = Mac().Replace(text, leftOut ?? Address);
        text = Ipv6().Replace(text, leftOut ?? Address);
        text = Ipv4().Replace(text, leftOut ?? Address);
        foreach (var name in _names) text = name.Replace(text, leftOut ?? Name);
        return text;
    }

    /// <summary>
    /// An error message as Windows or .NET wrote it, for a log: what stands in quotation marks is a name of something on this
    /// PC (a file, a service, a key), so it goes as well.
    /// </summary>
    public string CleanError(string message) => Clean(Quoted().Replace(message, m => m.Value[0] + Name + m.Value[^1]));

    /// <summary>The name, ignoring case, with no letter or digit right before or after it: "Tim" leaves "Timeout" readable.</summary>
    private static Regex WholeWord(string name) =>
        new(@"(?<![\p{L}\p{N}])" + Regex.Escape(name) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [GeneratedRegex(@"^\d+(\.\d+)+$")]
    private static partial Regex DottedNumber();

    [GeneratedRegex(@"^(192\.168|169\.254)\.\d{1,3}\.\d{1,3}$")]
    private static partial Regex HomeNetwork();

    [GeneratedRegex(@"[\p{L}\p{N}._%+-]+@[\p{L}\p{N}-]+(\.[\p{L}\p{N}-]+)+")]
    private static partial Regex Mail();

    // "PCI\VEN_10DE&DEV_2684...", "USB\VID_...", "\\?\DISPLAY#GSM5B7F#...", "\\.\PHYSICALDRIVE0".
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:ACPI|BTH\w*|DISPLAY|HDAUDIO|HID\w*|HTREE|INTELAUDIO|MONITOR|PCI|ROOT|SCSI|STORAGE|SW|SWD|SWC|USB|USBSTOR|UEFI)[\\#][^\s""'<>|\u001D-\u001F]+|\\\\[?.]\\[^\s""'<>|\u001D-\u001F]+", RegexOptions.IgnoreCase)]
    private static partial Regex DevicePath();

    [GeneratedRegex(@"\\\\[^\s\\""'<>|]+\\[^\r\n""'<>|\u001D-\u001F]*")]
    private static partial Regex SharePath();

    // A drive alone ("C:", "D:\") is no path. The rest of the line goes with it: a folder name can hold spaces.
    [GeneratedRegex(@"(?<![\p{L}\p{N}])[A-Za-z]:[\\/](?=[^\s""'<>|,;)\u001D-\u001F])[^\r\n""'<>|\u001D-\u001F]*|%[A-Za-z]+%\\[^\r\n""'<>|\u001D-\u001F]*")]
    private static partial Regex LocalPath();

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

    [GeneratedRegex(@"'[^'\r\n]+'|""[^""\r\n]+""|\u201E[^\u201C\u201D\r\n]+[\u201C\u201D]|\u201C[^\u201D\r\n]+\u201D|\u00AB[^\u00BB\r\n]+\u00BB")]
    private static partial Regex Quoted();
}
