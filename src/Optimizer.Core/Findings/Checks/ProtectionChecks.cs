using System.Globalization;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Hardware;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;

namespace Optimizer.Core.Findings.Checks;

/// <summary>What the checks of the group Protection share. None is rated, and none counts for the score.</summary>
internal static class ProtectionResult
{
    /// <summary>For a part that was not read: unknown. Without any extras there is no result, as for the other checks on them.</summary>
    public static IEnumerable<Finding> Unread(string id, HardwareProfile p) =>
        p.Extras is not null || p.ProbeFailed("Extras") ? [Finding.NotRead(id)] : [];

    public static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>
/// P.protection: virus protection, firewall, User Account Control and update settings as Windows Security Center reports
/// them, whichever product provides them. Only Windows' own verdict: no guess from a registry value or a service.
/// </summary>
public sealed class ProtectionCheck : IFindingCheck
{
    public const string Id = "P.protection";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Protection?.Health is not { } health) return ProtectionResult.Unread(Id, p);
        (string Name, ProviderHealth Health)[] areas =
        [
            ("antivirus", health.Antivirus), ("firewall", health.Firewall), ("uac", health.UserAccountControl), ("updates", health.Updates),
        ];
        var bad = areas.Where(a => a.Health is ProviderHealth.Poor or ProviderHealth.Snooze).Select(a => a.Name).ToList();
        // "Not monitored" says nothing about the state, so it is no all-clear for the two that matter most.
        var open = areas.Take(2).Any(a => a.Health is ProviderHealth.Unknown or ProviderHealth.NotMonitored);
        return
        [
            new Finding
            {
                Id = Id,
                Kind = FindingKind.Protection,
                Status = bad.Count > 0 ? FindingStatus.Problem : open ? FindingStatus.Unknown : FindingStatus.Ok,
                Variant = bad.Count switch { 0 => null, 1 => bad[0], _ => "several" },
                Facts = [.. areas.Select(a => new Fact("fact.protection." + a.Name, "@health" + a.Health))],
                Params = bad.ToDictionary(name => name, _ => "yes"),
            },
        ];
    }
}

/// <summary>
/// P.updates: how long ago the last cumulative update of Windows was installed, and a pause of updates. Microsoft releases
/// one every month: after 45 days one is missing, after 90 days two or more.
/// </summary>
/// <param name="now">The time to count from; null: the PC's clock.</param>
public sealed class UpdatesCheck(Func<DateTime>? now = null) : IFindingCheck
{
    public const string Id = "P.updates";
    public IReadOnlyList<string> DocIds => [Id];

    private const int NoteDays = 45, ProblemDays = 90;

    /// <summary>Windows itself offers a pause of up to 35 days; one day is added for the time of day and the time zone.</summary>
    private const int LongestPause = 36;

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Protection?.Updates is not { } u) return ProtectionResult.Unread(Id, p);
        var today = now?.Invoke() ?? DateTime.Now;
        // A Windows installed after the date of its last update package (the installation image already had it) starts at
        // its installation: nobody could have missed an update before.
        var last = new[] { u.LastCumulative, u.WindowsInstalled }.Max();
        var paused = u.PausedUntil is { } until && until > today ? until : (DateTime?)null;
        var days = last is { } l ? Math.Max(0, (int)(today - l).TotalDays) : (int?)null;
        var longPause = paused > today.AddDays(LongestPause);
        // An organization decides on its own schedule.
        var managed = p.Managed?.IsManaged == true;
        var status = longPause || days >= ProblemDays ? managed ? FindingStatus.Info : FindingStatus.Problem
            : paused is not null || days >= NoteDays ? FindingStatus.Info
            : days is null ? FindingStatus.Unknown
            : FindingStatus.Ok;
        return
        [
            new Finding
            {
                Id = Id,
                Kind = FindingKind.Protection,
                Status = status,
                Variant = status is not (FindingStatus.Problem or FindingStatus.Info) ? null
                    // A pause of a few weeks is fine, months without an update are not: the page names what is wrong.
                    : longPause ? "pausedLong" : paused is not null && !(days >= ProblemDays) ? "paused" : "old",
                Facts =
                [
                    new("fact.lastCumulative", last is { } at ? ProtectionResult.Day(at) : "@unknown"),
                    .. u.LastSearch is { } search ? [new Fact("fact.lastUpdateSearch", ProtectionResult.Day(search))] : Array.Empty<Fact>(),
                    .. paused is { } end ? [new Fact("fact.updatesPausedUntil", ProtectionResult.Day(end))] : Array.Empty<Fact>(),
                ],
                Params = new Dictionary<string, string>
                {
                    ["days"] = days?.ToString(CultureInfo.InvariantCulture) ?? "",
                    ["until"] = paused is { } day ? ProtectionResult.Day(day) : "",
                    ["managed"] = managed ? "yes" : "",
                },
            },
        ];
    }
}

/// <summary>
/// P.exclusions: exclusions of Microsoft Defender that Microsoft advises against (whole drives, temporary folders, .exe,
/// powershell.exe). Other ones, such as a game's folder, are only counted. Nothing to say while another program protects
/// the PC: Defender's exclusions do nothing then.
/// </summary>
public sealed class DefenderExclusionsCheck : IFindingCheck
{
    public const string Id = "P.exclusions";
    public IReadOnlyList<string> DocIds => [Id];

    private const int Shown = 12;

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Protection?.Defender is not { } d) return ProtectionResult.Unread(Id, p);
        if (!d.Active) return [];
        if (!d.ExclusionsRead) return [Finding.NotRead(Id)];
        var list = c.DefenderExclusions;
        // As Defender's service resolves them: with the machine's variables, not the user's.
        Func<string, string> expand = PathExpander.Machine.Expand;
        List<(string Label, string Value)> risky =
        [
            .. d.Folders.Where(f => list.AvoidsFolder(f, expand)).Select(f => ("fact.exclusionFolder", f)),
            .. d.Extensions.Where(list.AvoidsExtension).Select(e => ("fact.exclusionExtension", "." + e.TrimStart('.'))),
            .. d.Processes.Where(e => list.AvoidsProcess(e, expand)).Select(e => ("fact.exclusionProcess", e)),
        ];
        var others = d.Folders.Count + d.Extensions.Count + d.Processes.Count - risky.Count;
        return
        [
            new Finding
            {
                Id = Id,
                Kind = FindingKind.Protection,
                Status = risky.Count > 0 ? FindingStatus.Problem : FindingStatus.Ok,
                Contents = risky.Count > 0 ? Finding.HashOf(risky.Select(r => r.Value)) : null,
                Facts =
                [
                    .. risky.Take(Shown).Select(r => new Fact(r.Label, r.Value) { Personal = true }),
                    .. risky.Count > Shown ? [new Fact("fact.moreEntries", (risky.Count - Shown).ToString(CultureInfo.InvariantCulture))] : Array.Empty<Fact>(),
                    new("fact.exclusionsOther", others.ToString(CultureInfo.InvariantCulture)),
                ],
            },
        ];
    }
}

/// <summary>
/// P.rescue: the ways back when Windows does not start. A problem only without the recovery environment, which all of them
/// need: System Protection is off on many PCs from the start, and Tunero asks about it before the first change.
/// </summary>
public sealed class RescueCheck : IFindingCheck
{
    public const string Id = "P.rescue";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Protection?.Rescue is not { } r) return ProtectionResult.Unread(Id, p);
        static string OnOff(bool? on) => on switch { true => "@on", false => "@off", _ => "@unknown" };
        return
        [
            new Finding
            {
                Id = Id,
                Kind = FindingKind.Protection,
                Status = r.RecoveryEnvironment switch { true => FindingStatus.Ok, false => FindingStatus.Problem, _ => FindingStatus.Unknown },
                Facts =
                [
                    new("fact.recoveryEnvironment", OnOff(r.RecoveryEnvironment)),
                    new("fact.systemProtection", OnOff(r.SystemProtection)),
                    .. r.Snapshots is not { } copies ? Array.Empty<Fact>()
                        : copies.Count == 0 ? [new Fact("fact.driveCopies", "@none")]
                        : [new Fact("fact.driveCopies", copies.Count.ToString(CultureInfo.InvariantCulture)),
                           new Fact("fact.newestDriveCopy", copies.Max().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))],
                ],
            },
        ];
    }
}

/// <summary>
/// P.autostart: autostart entries in places or with values Windows does not use itself, which the Startup page marks as
/// unusual. A note and never a verdict: security programs and tools for developers use some of these places too.
/// </summary>
public sealed class UnusualAutostartCheck : IFindingCheck
{
    public const string Id = "P.autostart";
    public IReadOnlyList<string> DocIds => [Id];

    private const int Shown = 5;

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Protection?.UnusualAutostarts is not { } entries) return ProtectionResult.Unread(Id, p);
        return
        [
            new Finding
            {
                Id = Id,
                Kind = FindingKind.Protection,
                Status = entries.Count > 0 ? FindingStatus.Info : FindingStatus.Ok,
                Contents = entries.Count > 0 ? Finding.HashOf(entries.Select(e => e.Key)) : null,
                Facts = entries.Count == 0 ? [new Fact("fact.unusualAutostart", "@none")] :
                [
                    .. entries.Take(Shown).Select(e => new Fact(LabelFor(e.Kind), e.Name) { Personal = true }),
                    .. entries.Count > Shown ? [new Fact("fact.moreEntries", (entries.Count - Shown).ToString(CultureInfo.InvariantCulture))] : Array.Empty<Fact>(),
                ],
            },
        ];
    }

    /// <summary>The place in plain words.</summary>
    internal static string LabelFor(StartupKind kind) => "fact.unusual." + kind switch
    {
        StartupKind.Winlogon => "signIn",
        StartupKind.ImageHijack or StartupKind.SilentProcessExit or StartupKind.FileTypeHijack => "insteadOfProgram",
        StartupKind.AppInit or StartupKind.AppCertDll => "everyProgram",
        StartupKind.CommandAutoRun => "commandPrompt",
        StartupKind.BootExecute => "beforeWindows",
        StartupKind.WmiConsumer => "event",
        StartupKind.ExplorerAddOn or StartupKind.ShellExtension or StartupKind.Codec => "component",
        _ => "start",
    };
}

/// <summary>
/// P.remoteTools: programs that let somebody else see and control this PC, one note each, so an ignored one does not hide
/// the next. Many families use them on purpose, and a caller who says he is from Microsoft uses them too.
/// </summary>
public sealed class RemoteToolsCheck : IFindingCheck
{
    public const string Id = "P.remoteTools";
    public IReadOnlyList<string> DocIds => [Id];

    public IEnumerable<Finding> Evaluate(HardwareProfile p, CatalogData c)
    {
        if (p.Extras?.Protection?.RemoteTools is not { } tools) return ProtectionResult.Unread(Id, p);
        if (tools.Count == 0) return [new Finding { Id = Id, Kind = FindingKind.Protection, Status = FindingStatus.Ok }];
        return tools.Select(t => new Finding
        {
            Id = Id,
            InstanceKey = t.Id,
            Subject = t.Name,
            Kind = FindingKind.Protection,
            Status = FindingStatus.Info,
            Facts =
            [
                new("fact.remoteProgram", t.Name),
                .. t.StartsWithWindows is { } starts ? [new Fact("fact.startsWithWindows", starts ? "@yes" : "@no")] : Array.Empty<Fact>(),
                .. t.Confirmed ? Array.Empty<Fact>() : [new Fact("fact.programConfirmed", "@nameOnly")],
            ],
            Params = new Dictionary<string, string> { ["tool"] = t.Name, ["unconfirmed"] = t.Confirmed ? "" : "yes" },
        });
    }
}
