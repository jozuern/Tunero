using System.Text.RegularExpressions;

namespace Optimizer.App.Services;

/// <summary>
/// Titles for scheduled tasks and sign-in entries. Their names often end with something that only tells accounts or installs
/// apart: an account's SID, an install id or a GUID ("OneDrive Startup Task-S-1-5-21-...-1001"). A title leaves that out, and
/// where two entries of a list would then have the same one, it says what tells them apart.
/// </summary>
internal static partial class TaskTitles
{
    /// <summary>
    /// The last words that only tell installs apart: the account's SID after a space, a dash or an underscore and a 16 digit
    /// install id (Mozilla\Firefox Background Update S-1-5-21-...-1000 308046B0AF4A39CB), or a GUID in braces
    /// (NvDriverUpdateCheckDaily_{B2FE1952-...}, MicrosoftEdgeUpdateTaskMachineCore{7937F8DE-...}), before the number of a
    /// second action. Only at the end, so a task that merely has a SID inside its name keeps it, and never the whole last part
    /// of a path. A Run value can have the install id too (Mozilla-Firefox-308046B0AF4A39CB).
    /// </summary>
    [GeneratedRegex(@"^(?<name>.+?)(?:(?:\s+|(?<!\\)[-_])S-1-5-21(?:-\d+){4})?(?:[\s_-]+[0-9A-Fa-f]{16})?(?:(?<!\\)[-_]?\{[0-9A-Fa-f]{8}(?:-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}\})?(?<action>\s\(\d+\))?$",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Suffix();

    /// <summary>A folder of a task's path that is only the account's SID (SoftLanding\S-1-5-21-...-1000\Task), with something after it.</summary>
    [GeneratedRegex(@"(?<=^|\\)S-1-5-21(?:-\d+){4}\\(?=.)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex AccountFolder();

    [GeneratedRegex(@"S-1-5-21(?:-\d+){4}(?!\d)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex Sid();

    /// <summary>The name or path without the account's SID and the install id or GUID at the end.</summary>
    public static string Of(string name)
    {
        try
        {
            return AccountFolder().Replace(Suffix().Match(name) is { Success: true } m ? m.Groups["name"].Value + m.Groups["action"].Value : name, "");
        }
        catch (RegexMatchTimeoutException)
        {
            return name;
        }
    }

    /// <summary>
    /// The titles of a list's entries by their names. Where several accounts of the PC have the same task, the title names the
    /// account ("OneDrive Startup Task (Anna)"); what is still the same after that keeps its whole name.
    /// </summary>
    /// <param name="accounts">The names of the accounts (<see cref="Accounts"/>).</param>
    public static IReadOnlyDictionary<string, string> ForList(IEnumerable<string> names, IReadOnlyDictionary<string, string> accounts) =>
        FirstToDiffer(names, [Of, n => WithAccount(Of(n), n, accounts), n => n]);

    /// <summary>
    /// The titles of tasks by their paths, for a table whose folder has a column of its own: the last part of the path. Where two
    /// would be the same, the account or else the folder is part of the title, and only then the ids too.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ForTasks(IEnumerable<string> paths, IReadOnlyDictionary<string, string> accounts) =>
        FirstToDiffer(paths,
        [
            p => Of(Last(p)), p => WithAccount(Of(Last(p)), p, accounts), p => Of(p.TrimStart('\\')), p => WithAccount(Of(p.TrimStart('\\')), p, accounts), p => p.TrimStart('\\'),
        ]);

    /// <summary>
    /// The names of the accounts whose SIDs stand in names that would have the same title: nothing is asked for where the titles
    /// differ anyway. Not on the UI thread: a name can come from a domain controller.
    /// </summary>
    /// <param name="nameOf">"PC\Anna" for a SID; null for an account that is gone.</param>
    public static IReadOnlyDictionary<string, string> Accounts(IEnumerable<string> names, Func<string, string?> nameOf) =>
        names.Distinct(StringComparer.OrdinalIgnoreCase).GroupBy(n => Of(Last(n)), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .SelectMany(g => g).Select(SidIn).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(sid => (Sid: sid, Name: nameOf(sid))).Where(a => a.Name is { Length: > 0 })
            .ToDictionary(a => a.Sid, a => a.Name![(a.Name!.LastIndexOf('\\') + 1)..], StringComparer.OrdinalIgnoreCase);

    private static string WithAccount(string title, string name, IReadOnlyDictionary<string, string> accounts) =>
        SidIn(name) is { } sid && accounts.TryGetValue(sid, out var account) && !title.Contains(sid, StringComparison.OrdinalIgnoreCase) ? $"{title} ({account})" : title;

    private static string? SidIn(string name)
    {
        try
        {
            return Sid().Match(name) is { Success: true } m ? m.Value : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    private static string Last(string path) => path[(path.LastIndexOf('\\') + 1)..];

    /// <summary>For each name the first way to write it that no other name shares; the last way is taken as it is.</summary>
    private static Dictionary<string, string> FirstToDiffer(IEnumerable<string> names, IReadOnlyList<Func<string, string>> ways)
    {
        var all = names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var way in ways)
            foreach (var g in all.Where(n => !titles.ContainsKey(n)).GroupBy(way, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1 || way == ways[^1]).ToList())
                foreach (var name in g) titles[name] = g.Key;
        return titles;
    }
}
