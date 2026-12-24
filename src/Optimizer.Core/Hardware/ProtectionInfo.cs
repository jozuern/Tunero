namespace Optimizer.Core.Hardware;

/// <summary>What Windows Security Center says about one kind of protection (WSC_SECURITY_PROVIDER_HEALTH).</summary>
public enum ProviderHealth
{
    /// <summary>The Security Center service does not run, or it did not answer.</summary>
    Unknown,
    Good,
    NotMonitored,

    /// <summary>"The computer may be at risk": off, out of date or expired.</summary>
    Poor,

    /// <summary>Paused by the user or the program.</summary>
    Snooze,
}

/// <summary>Windows' own verdict per kind of protection, whichever product provides it.</summary>
public sealed record SecurityHealth(ProviderHealth Antivirus, ProviderHealth Firewall, ProviderHealth UserAccountControl, ProviderHealth Updates);

/// <summary>Microsoft Defender: whether it is the virus protection of this PC, and what it was told not to scan.</summary>
/// <param name="ExclusionsRead">False: Windows shows the exclusions only to administrators, or a policy hides them from everybody.</param>
public sealed record DefenderInfo(bool Active, bool ExclusionsRead, IReadOnlyList<string> Folders, IReadOnlyList<string> Extensions, IReadOnlyList<string> Processes);

/// <summary>When Windows last got updates. Times are local; null = not known.</summary>
/// <param name="LastCumulative">Installation of the newest cumulative update (it brings all earlier fixes too).</param>
/// <param name="WindowsInstalled">Installation of Windows, or of its last yearly version.</param>
/// <param name="LastSearch">The last search of Windows Update that worked.</param>
/// <param name="PausedUntil">The end of a pause that was set in Settings or by a tool, also when it is over.</param>
public sealed record UpdateHistoryInfo(DateTime? LastCumulative, DateTime? WindowsInstalled, DateTime? LastSearch, DateTime? PausedUntil);

/// <summary>The ways back when Windows does not start or a change went wrong.</summary>
/// <param name="RecoveryEnvironment">Windows Recovery Environment set up and on; null = not known.</param>
/// <param name="SystemProtection">System Restore on for the Windows drive; null = not known.</param>
/// <param name="Snapshots">
/// The copies of the Windows drive that System Restore, point-in-time restore and backup programs keep, by time; null =
/// not known (only administrators may list them). Windows does not say which of them made a copy.
/// </param>
public sealed record RescueInfo(bool? RecoveryEnvironment, bool? SystemProtection, IReadOnlyList<DateTime>? Snapshots);

/// <summary>An autostart entry in a place or with a value Windows does not use itself.</summary>
/// <param name="Key">The scanner's key of the entry.</param>
public sealed record UnusualAutostart(Startup.StartupKind Kind, string Name, string Key);

/// <summary>A remote control program found on this PC.</summary>
/// <param name="Confirmed">A valid signature of its maker, or its entry in the list of installed programs; false: only the file name fits.</param>
/// <param name="StartsWithWindows">As a service or at sign-in; null when only its entry in the list of programs was found.</param>
public sealed record RemoteToolPresence(string Id, string Name, bool Confirmed, bool? StartsWithWindows);

/// <summary>Whether this PC is protected and could be rescued. Every part is null when it could not be read.</summary>
public sealed record ProtectionInfo
{
    public SecurityHealth? Health { get; init; }
    public DefenderInfo? Defender { get; init; }
    public UpdateHistoryInfo? Updates { get; init; }
    public RescueInfo? Rescue { get; init; }
    public IReadOnlyList<UnusualAutostart>? UnusualAutostarts { get; init; }
    public IReadOnlyList<RemoteToolPresence>? RemoteTools { get; init; }

    /// <summary>
    /// Another antivirus program protects this PC: Windows is satisfied with its virus protection, and that is not Defender.
    /// Null when Windows does not say.
    /// </summary>
    public bool? OtherAntivirus => Health?.Antivirus switch
    {
        null or ProviderHealth.Unknown => null,
        ProviderHealth.Good => Defender is { } d ? !d.Active : null,
        _ => false,
    };
}
