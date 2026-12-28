using System.Text.RegularExpressions;
using Optimizer.Core.Actions;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Apps;

public sealed class AppCatalog
{
    public List<AppEntry> Apps { get; init; } = [];
}

/// <summary>How an app of the catalog is installed: elevated for the whole PC, or as the signed-in user into their profile.</summary>
public enum AppScope { Machine, User }

public sealed class AppEntry : IBilingual
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Category { get; init; } = "tools";

    /// <summary>Machine = installed elevated; User = per-user installer, started as the signed-in user.</summary>
    public AppScope Scope { get; init; } = AppScope.Machine;

    /// <summary>
    /// winget --scope ("machine" or "user") for packages that offer both installers: winget prefers the per-user one by
    /// default, also when it runs elevated. Null = winget's choice.
    /// </summary>
    public string? WingetScope { get; init; }

    /// <summary>
    /// winget --installer-type for packages whose manifest offers several installers, when winget's own pick installs the
    /// wrong thing (Microsoft.DirectX: winget prefers the packaged framework, games need the classic web setup). Null =
    /// winget's choice.
    /// </summary>
    public string? InstallerType { get; init; }

    /// <summary>Regex on installed program names; empty = cannot be detected.</summary>
    public string Detect { get; init; } = "";

    public string En { get; init; } = "";
    public string De { get; init; } = "";


    public bool IsInstalled(IEnumerable<InstalledProgram> programs) => programs.Any(p => IsNamed(p.Name));

    /// <summary>An installed program with this name is this app.</summary>
    public bool IsNamed(string program) =>
        Detect.Length > 1 && Regex.IsMatch(program, Detect, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
}

/// <summary>
/// winget (App Installer) for the app page. Machine-scope installs run elevated with streamed output; per-user
/// installers (Discord, Spotify) are started as the signed-in user, so they land in that user's profile.
/// </summary>
public static class Winget
{
    private const string PackageRepository = @"SOFTWARE\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\PackageRepository\Packages";

    /// <summary>
    /// winget.exe for elevated runs: only from the App Installer package folder under Program Files\WindowsApps (writable
    /// only by TrustedInstaller), found through the machine's package repository (HKLM, admin-only). Never the execution
    /// alias in the user's WindowsApps folder: the user can put any program there, and this process runs it as admin.
    /// </summary>
    public static string? FindTrusted() => FindTrusted(ReadPackageFolders());

    public static string? FindTrusted(IEnumerable<(string Package, string Folder)> packages)
    {
        var protectedRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + "\\";
        return packages
            .Select(p => (Version: PackageVersion(p.Package), p.Folder))
            .Where(p => p.Version is not null && p.Folder.StartsWith(protectedRoot, StringComparison.OrdinalIgnoreCase) && !p.Folder.Contains("..", StringComparison.Ordinal))
            .OrderByDescending(p => p.Version)
            .Select(p => Path.Combine(p.Folder, "winget.exe"))
            .FirstOrDefault(p => File.Exists(p) && Platform.SafeDelete.HasNoLinks(p));
    }

    /// <summary>
    /// winget.exe for installers started as the signed-in user (they run with that user's rights anyway): the user's
    /// execution alias, else the package folder.
    /// </summary>
    public static string? FindForUser(string? profilePath)
    {
        if (profilePath is not null)
        {
            var alias = Path.Combine(profilePath, @"AppData\Local\Microsoft\WindowsApps\winget.exe");
            if (File.Exists(alias)) return alias;
        }
        return FindTrusted();
    }

    /// <summary>"Microsoft.DesktopAppInstaller_1.29.380.0_x64__8wekyb3d8bbwe" -> 1.29.380.0; other packages (language, bundle) -> null.</summary>
    public static Version? PackageVersion(string package)
    {
        const string prefix = "Microsoft.DesktopAppInstaller_", suffix = "_x64__8wekyb3d8bbwe";
        if (!package.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !package.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return null;
        return Version.TryParse(package[prefix.Length..^suffix.Length], out var v) ? v : null;
    }

    /// <summary>Packages registered for the machine whose full name starts with <paramref name="prefix"/>, with their folders.</summary>
    internal static List<(string Package, string Folder)> ReadPackageFolders(string prefix = "Microsoft.DesktopAppInstaller_")
    {
        var list = new List<(string, string)>();
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(PackageRepository);
            foreach (var name in key?.GetSubKeyNames().Where(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ?? [])
            {
                using var sub = key!.OpenSubKey(name);
                if (sub?.GetValue("Path") is string folder) list.Add((name, folder));
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }
        return list;
    }

    /// <summary>
    /// What may stand after winget --id: nothing but id characters, and none at the start that would make a switch of it. Ids
    /// come from the app list, from winget's own tables and from a file the user imports.
    /// </summary>
    public static bool IsSafeId(string id) => id.Length is > 2 and < 100 && char.IsAsciiLetterOrDigit(id[0]) && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '+');

    public static string InstallArguments(string id, string? scope = null, string? installerType = null) =>
        $"install --id {id} --exact --source winget{ScopeArgument(scope)}{InstallerTypeArgument(installerType)} --accept-package-agreements --accept-source-agreements --silent --disable-interactivity";

    /// <summary>Upgrades one package to the newest version in the winget source (nothing to do when it is current).</summary>
    public static string UpgradeArguments(string id) =>
        $"upgrade --id {id} --exact --source winget --accept-package-agreements --accept-source-agreements --silent --disable-interactivity";

    /// <summary>
    /// Updates a machine-scope app with progress lines. Returns winget's exit code (0 = updated or already current). No
    /// time limit: ending an installer halfway can leave the app half updated.
    /// </summary>
    public static Task<int> UpgradeAsync(IProcessRunner processes, string winget, AppEntry app, IProgress<string>? lines, CancellationToken ct)
    {
        if (!IsSafeId(app.Id)) throw new ArgumentException($"invalid winget id \"{app.Id}\"");
        return processes.RunAsync(winget, UpgradeArguments(app.Id), null, ct, lines);
    }

    /// <summary>
    /// Upgrades every package of one scope with a newer version in the winget source. Machine-scope packages run in the
    /// elevated app; per-user packages run as the signed-in user (an elevated run would install them for the wrong
    /// account or be refused, and would also try to replace a running copy of this app installed by winget).
    /// </summary>
    public static string UpgradeAllArguments(string scope) => scope is "machine" or "user"
        ? $"upgrade --all --scope {scope} --source winget --accept-package-agreements --accept-source-agreements --silent --disable-interactivity"
        : throw new ArgumentException($"unknown scope {scope}");

    /// <summary>
    /// winget pin add or remove for Tunero's own package. A pinned package is left out of upgrade --all, while winget
    /// upgrade --id (Tunero's own Update) still updates it (Microsoft, "pin command"): Update all pins a running winget copy
    /// of Tunero, which winget cannot replace ("remove: Access is denied", seen in the VM).
    /// </summary>
    public static string PinArguments(string verb) => PinArguments(verb, Updates.WingetPackage.Id);

    /// <summary>
    /// The same for any package: an app the user leaves out of Update all for good. The pin is winget's own, so it holds in
    /// every winget run of this account and stays when Tunero is removed.
    /// </summary>
    public static string PinArguments(string verb, string id) => !IsSafeId(id) ? throw new ArgumentException($"invalid winget id \"{id}\"") : verb switch
    {
        "add" or "remove" => $"pin {verb} --id {id} --exact --source winget --accept-source-agreements --disable-interactivity",
        // Lists this package's pin only (none: "There are no pins configured" or an empty table).
        "list" => $"pin list --id {id} --exact --source winget --accept-source-agreements --disable-interactivity",
        _ => throw new ArgumentException($"unknown pin verb {verb}"),
    };

    /// <summary>Every pin of this account in the winget source.</summary>
    public const string PinsArguments = "pin list --source winget --accept-source-agreements --disable-interactivity";

    /// <summary>The pinned packages (name, id, version), read from the table winget pin list prints; none without a pin.</summary>
    public static Task<IReadOnlyList<WingetSearchResult>> ListPinsAsync(IProcessRunner processes, string winget, CancellationToken ct, TimeSpan? limit = null) =>
        RunTableAsync(processes, winget, PinsArguments, ParseSearch, ct, limit);

    /// <summary>The installed programs winget knows from its community repository: name, id and version. Installs nothing.</summary>
    public const string InstalledArguments = "list --source winget --accept-source-agreements --disable-interactivity";

    /// <summary>
    /// The installed programs of the winget repository, without the parts Windows brings or keeps itself
    /// (<see cref="ComesWithWindows"/>) and without Tunero: a list to install on another PC.
    /// </summary>
    public static async Task<IReadOnlyList<WingetSearchResult>> ListInstalledAsync(IProcessRunner processes, string winget, CancellationToken ct) =>
        [.. (await RunTableAsync(processes, winget, InstalledArguments, ParseSearch, ct)).DistinctBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .Where(p => !ComesWithWindows(p.Id) && !p.Id.Equals(Updates.WingetPackage.Id, StringComparison.OrdinalIgnoreCase))];

    /// <summary>winget itself, Edge and the runtimes of Store apps: on every Windows 11, updated by Windows.</summary>
    public static bool ComesWithWindows(string id) =>
        id.Equals("Microsoft.AppInstaller", StringComparison.OrdinalIgnoreCase) || id.Equals("Microsoft.Edge", StringComparison.OrdinalIgnoreCase)
        || id.Equals("Microsoft.EdgeWebView2Runtime", StringComparison.OrdinalIgnoreCase) || id.StartsWith("Microsoft.WindowsAppRuntime.", StringComparison.OrdinalIgnoreCase)
        || id.StartsWith("Microsoft.VCLibs.", StringComparison.OrdinalIgnoreCase) || id.StartsWith("Microsoft.UI.Xaml.", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether winget pin list printed a pin for Tunero. pin add says "There is already a pin" with exit code 0 (seen in the
    /// VM), so only the list before the run tells whether a pin was the user's own.
    /// </summary>
    public static bool ListsTuneroPin(IEnumerable<string> lines) =>
        lines.Any(l => l.Contains(Updates.WingetPackage.Id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// <see cref="UpgradeAllArguments"/> for the signed-in user's own programs, as a script (<see cref="Platform.UserRun"/>). From a
    /// winget copy of Tunero it pins Tunero, updates the rest, and removes the pin again only when there was none before (a pin the
    /// user set stays); the exit code is the update's in both.
    /// </summary>
    public static string UpgradeAllScript(string winget, bool withoutTunero)
    {
        var w = Platform.PowerShellScript.Quote(winget);
        var update = $"& {w} {UpgradeAllArguments("user")}";
        return !withoutTunero ? update
            : $"$pinned = -not ((& {w} {PinArguments("list")}) -like '*{Updates.WingetPackage.Id}*'); " +
              $"if ($pinned) {{ & {w} {PinArguments("add")} | Out-Null }}; " +
              $"{update}; $code = $LASTEXITCODE; " +
              $"if ($pinned) {{ & {w} {PinArguments("remove")} | Out-Null }}; $global:LASTEXITCODE = $code";
    }

    /// <summary>Only the two values winget documents; anything else is left out.</summary>
    private static string ScopeArgument(string? scope) => scope is "machine" or "user" ? $" --scope {scope}" : "";

    /// <summary>Only installer types winget documents; anything else is left out.</summary>
    private static string InstallerTypeArgument(string? type) =>
        type is "exe" or "msi" or "msix" or "inno" or "nullsoft" or "wix" or "burn" ? $" --installer-type {type}" : "";

    /// <summary>Installs a machine-scope app with progress lines. Returns winget's exit code (0 = success). No time limit, as for <see cref="UpgradeAsync"/>.</summary>
    public static Task<int> InstallAsync(IProcessRunner processes, string winget, AppEntry app, IProgress<string>? lines, CancellationToken ct, TimeSpan? limit = null)
    {
        if (!IsSafeId(app.Id)) throw new ArgumentException($"invalid winget id \"{app.Id}\"");
        if (app.Scope == AppScope.User) throw new InvalidOperationException("per-user apps are started with InstallForUser");
        return processes.RunAsync(winget, InstallArguments(app.Id, app.WingetScope, app.InstallerType), limit, ct, lines);
    }

    /// <summary>Installs a per-user app, as a script for the signed-in user (<see cref="Platform.UserRun"/>).</summary>
    public static string InstallScript(string winget, AppEntry app) => IsSafeId(app.Id)
        ? $"& {Platform.PowerShellScript.Quote(winget)} {InstallArguments(app.Id, app.WingetScope, app.InstallerType)}"
        : throw new ArgumentException($"invalid winget id \"{app.Id}\"");

    /// <summary>
    /// Installs a per-user app for the signed-in user and waits for winget: run directly when this process is not elevated
    /// (it is that user), else as that user through a one-time task (<see cref="DeElevatedLauncher.RunAsUserAndWaitAsync"/>),
    /// so the app lands in the user's profile and installers that refuse administrator rights run. Returns winget's exit
    /// code, or null when it could not be started or took longer than <paramref name="limit"/>.
    /// </summary>
    public static Task<int?> InstallForUserAndWaitAsync(IProcessRunner processes, string winget, AppEntry app, ElevationInfo? elevation, TimeSpan limit, CancellationToken ct)
    {
        if (!IsSafeId(app.Id)) throw new ArgumentException($"invalid winget id \"{app.Id}\"");
        var arguments = InstallArguments(app.Id, app.WingetScope, app.InstallerType);
        if (elevation is { IsElevated: false }) return RunDirectAsync();
        return elevation?.SessionUser is { } user
            ? Task.Run(() => DeElevatedLauncher.RunAsUserAndWaitAsync(winget, arguments, user, limit, ct), ct)
            : Task.FromResult<int?>(null);

        async Task<int?> RunDirectAsync()
        {
            try
            {
                return await processes.RunAsync(winget, arguments, limit, ct, null);
            }
            catch (TimeoutException)
            {
                return null;
            }
        }
    }

    /// <summary>APPINSTALLER_CLI_ERROR_UPDATE_NOT_APPLICABLE: already installed, no newer version in the source.</summary>
    public const int UpdateNotApplicable = unchecked((int)0x8A15002B);

    /// <summary>winget's documented exit codes that are not failures for an install request.</summary>
    public static bool IsSuccess(int exitCode) => exitCode is 0
        or UpdateNotApplicable
        or unchecked((int)0x8A150109); // APPINSTALLER_CLI_ERROR_INSTALL_REBOOT_REQUIRED_TO_FINISH

    /// <summary>
    /// Windows' codes for a server that cannot be reached, which winget passes on: the name has no address, no connection, no
    /// answer in time, the connection broke off or was reset (https://learn.microsoft.com/windows/win32/wininet/wininet-errors).
    /// </summary>
    private static readonly int[] NoConnectionCodes = [.. new[] { 12007, 12029, 12002, 12030, 12031 }.Select(e => unchecked((int)0x80070000) | e)];

    public static bool IsNoConnection(int exitCode) => NoConnectionCodes.Contains(exitCode);

    /// <summary>The same for a run that only says it in its output: "0x80072ee7 : The server name or address could not be resolved".</summary>
    public static bool SaysNoConnection(string output) => NoConnectionCodes.Any(c => output.Contains($"0x{c:x8}", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// APPINSTALLER_CLI_ERROR_NO_APPLICABLE_INSTALLER: for an install with --scope, the package has no installer of that
    /// scope. Its listing may also name none at all (exe and msi installers): winget then refuses either scope and
    /// installs it only without one.
    /// </summary>
    public const int NoApplicableInstaller = unchecked((int)0x8A150010);

    /// <summary>APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND: a search found nothing.</summary>
    public const int NoPackagesFound = unchecked((int)0x8A150014);

    // ---------------- search ----------------

    /// <summary>A search goes into a command line: letters, digits, spaces and . - _ + only, 2 to 60 characters.</summary>
    public static bool IsSafeQuery(string query) =>
        query.Trim().Length is >= 2 and <= 60 && query.All(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '_' or '+');

    /// <summary>A substring search of name, id and moniker in the winget community repository (not the Store), at most 50 results.</summary>
    public static string SearchArguments(string query) =>
        IsSafeQuery(query) ? $"search --query \"{query.Trim()}\" --source winget --count 50 --accept-source-agreements --disable-interactivity"
        : throw new ArgumentException($"invalid search \"{query}\"");

    /// <summary>
    /// The table winget search prints: a header, a line of dashes, then one package per line in fixed-width columns. The
    /// headers are translated, so the columns are found by where the header words start; the first three are always name,
    /// id and version. Rows whose id winget shortened (ending in an ellipsis) or that hold anything but id characters are left out, and so
    /// are the notes below the table (empty lines are already gone when the lines come from <see cref="IProcessRunner.RunAsync"/>).
    /// </summary>
    public static IReadOnlyList<WingetSearchResult> ParseSearch(string output) =>
        Table(output, 3).Select(c => new WingetSearchResult(c[0], c[1], c[2])).ToList();

    /// <summary>
    /// Lists the packages winget can update from its community repository: name, id, installed and available version
    /// (no source column with --source). Reads winget's catalog; installs nothing.
    /// </summary>
    public const string UpgradesArguments = "upgrade --source winget --accept-source-agreements --disable-interactivity";

    /// <summary>
    /// The table winget upgrade prints, read as <see cref="ParseSearch"/> reads search's (name, id, version, available).
    /// Only the first table: a second one below it lists pinned packages that need explicit targeting.
    /// </summary>
    public static IReadOnlyList<WingetUpgrade> ParseUpgrades(string output) =>
        Table(output, 4).Where(c => c[2].Length > 0 && c[3].Length > 0).Select(c => new WingetUpgrade(c[0], c[1], c[2], c[3])).ToList();

    /// <summary>The cells of each package row of the first table, the first <paramref name="columns"/> columns (see <see cref="ParseSearch"/>).</summary>
    private static List<string[]> Table(string output, int columns)
    {
        // Progress spinners are written with carriage returns: only the text after the last one is on screen.
        var lines = output.Split('\n').Select(l => l.TrimEnd('\r')).Select(l => l[(l.LastIndexOf('\r') + 1)..]).ToList();
        static bool IsRule(string l) => l.Trim() is { Length: >= 10 } t && t.All(c => c == '-');
        var dashes = lines.FindIndex(IsRule);
        if (dashes < 1) return [];
        // winget pads its columns by display width: a Chinese or Japanese character takes two cells, so the columns are
        // measured in cells, not characters (a name in CJK would shift every column after it).
        var header = lines[dashes - 1];
        var starts = Enumerable.Range(0, header.Length).Where(i => header[i] != ' ' && (i == 0 || header[i - 1] == ' ')).Select(i => Cells(header, i)).ToList();
        if (starts.Count < columns) return [];
        var list = new List<string[]>();
        foreach (var line in lines.Skip(dashes + 1))
        {
            // A second table (winget upgrade lists pinned packages below the first) starts with its own rule.
            if (string.IsNullOrWhiteSpace(line) || IsRule(line)) break;
            string Cut(int from, int to)
            {
                var (a, b) = (IndexAtCell(line, from), IndexAtCell(line, to));
                return a >= line.Length ? "" : line[a..b].Trim();
            }
            var cells = Enumerable.Range(0, columns).Select(c => Cut(starts[c], c + 1 < starts.Count ? starts[c + 1] : int.MaxValue)).ToArray();
            var (name, id) = (cells[0], cells[1]);
            // Ids in the winget repository are Publisher.Package: a line without a dot is a note below the table.
            if (id.Contains('\u2026') || !IsSafeId(id) || !id.Contains('.') || name.Length == 0) continue;
            list.Add(cells);
        }
        return list;
    }

    /// <summary>The display cells of <paramref name="text"/> before <paramref name="index"/>.</summary>
    private static int Cells(string text, int index)
    {
        var cells = 0;
        for (var i = 0; i < index && i < text.Length; i++) cells += CellWidth(text[i]);
        return cells;
    }

    /// <summary>The character index where cell <paramref name="cell"/> starts (the length when the line is shorter).</summary>
    private static int IndexAtCell(string text, int cell)
    {
        var cells = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (cells >= cell) return i;
            cells += CellWidth(text[i]);
        }
        return text.Length;
    }

    /// <summary>East Asian wide and full-width characters take two cells, the second half of a surrogate pair none.</summary>
    private static int CellWidth(char c) => c switch
    {
        >= 'ᄀ' and <= 'ᅟ' or >= '⺀' and <= '꓏' or >= '가' and <= '힣' or >= '豈' and <= '﫿'
            or >= '︰' and <= '﹏' or >= '＀' and <= '｠' or >= '￠' and <= '￦' => 2,
        _ when char.IsHighSurrogate(c) => 2,
        _ when char.IsLowSurrogate(c) => 0,
        _ => 1,
    };

    /// <summary>
    /// Runs the search with the trusted winget; the packages it found (empty when none). A failed search (the source
    /// could not be opened) throws with winget's own last line, instead of reading as "nothing found". A winget that has
    /// not answered within <see cref="ToolTimeouts.PackageList"/> is ended (<see cref="TimeoutException"/>).
    /// </summary>
    public static Task<IReadOnlyList<WingetSearchResult>> SearchAsync(IProcessRunner processes, string winget, string query, CancellationToken ct) =>
        RunTableAsync(processes, winget, SearchArguments(query), ParseSearch, ct);

    /// <summary>
    /// Runs winget upgrade (the list only) with the trusted winget: the packages with a newer version in its repository.
    /// A failed run (the source could not be opened) throws with winget's own last line, and a winget that does not answer
    /// is ended, as <see cref="SearchAsync"/> does.
    /// </summary>
    public static Task<IReadOnlyList<WingetUpgrade>> ListUpgradesAsync(IProcessRunner processes, string winget, CancellationToken ct) =>
        RunTableAsync(processes, winget, UpgradesArguments, ParseUpgrades, ct);

    /// <summary>
    /// Runs a winget command that prints a table and parses it. Nothing found with an exit code other than success or
    /// "no packages found" is a failure, reported with winget's last line.
    /// </summary>
    private static async Task<IReadOnlyList<T>> RunTableAsync<T>(IProcessRunner processes, string winget, string arguments, Func<string, IReadOnlyList<T>> parse, CancellationToken ct, TimeSpan? limit = null)
    {
        var output = new System.Text.StringBuilder();
        var code = await processes.RunAsync(winget, arguments, limit ?? ToolTimeouts.PackageList, ct, new SynchronousProgress(l => { lock (output) output.AppendLine(l); }));
        string text;
        lock (output) text = output.ToString();
        var found = parse(text);
        if (found.Count == 0 && code is not (0 or NoPackagesFound))
            throw new WingetException(text.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? $"winget 0x{code:X8}", IsNoConnection(code) || SaysNoConnection(text));
        return found;
    }

    /// <summary>Reports on the reading thread: the parse after the run must see every line.</summary>
    private sealed class SynchronousProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }
}

/// <summary>winget ended with an error instead of its table.</summary>
/// <param name="message">Its last line.</param>
/// <param name="noConnection">Its server could not be reached.</param>
public sealed class WingetException(string message, bool noConnection) : InvalidOperationException(message)
{
    public bool NoConnection => noConnection;
}

/// <summary>A package winget can update: its installed and its newest version.</summary>
public sealed record WingetUpgrade(string Name, string Id, string Version, string Available);

/// <summary>One result of a winget search.</summary>
public sealed record WingetSearchResult(string Name, string Id, string Version)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Name;
}
