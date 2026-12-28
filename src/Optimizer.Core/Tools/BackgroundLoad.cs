namespace Optimizer.Core.Tools;

/// <summary>Which programs count as busy in the background (F11), and the sample that finds them.</summary>
public static class BackgroundLoad
{
    /// <summary>A share of the whole processor that counts, whatever the number of threads.</summary>
    public const double Share = 0.05;

    /// <summary>
    /// Half a thread counts as well: a program stuck on one thread is 6 % of a processor with 16 threads, but only 3 % of
    /// one with 32, and costs a game the same.
    /// </summary>
    public const double Threads = 0.5;

    private static readonly HashSet<string> Essential = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "Idle", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "dwm", "fontdrvhost", "explorer",
        "svchost", "audiodg", "Memory Compression", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost", "ctfmon",
        "WmiPrvSE", "taskhostw", "RuntimeBroker", "sihost", "dllhost", "conhost", "spoolsv", "Tunero", "PCOptimizer",
    };

    // What each of them does: Activity.ProgramRules, with its sources.
    private static readonly HashSet<string> Maintenance = new(StringComparer.OrdinalIgnoreCase) { "MsMpEng", "SearchIndexer", "TiWorker", "TrustedInstaller" };

    /// <summary>
    /// The virus protection, the search index and updates of Windows: they stop on their own, and nobody should be told to
    /// close them.
    /// </summary>
    public static bool IsMaintenance(string name) => Maintenance.Contains(name);

    /// <param name="threads">Threads of the processor; null when not known, then only the share counts.</param>
    public static bool IsBusy(ProcessCpu process, int? threads) =>
        !Essential.Contains(process.Name) && (process.CpuShare >= Share || process.CpuShare * (threads ?? 0) >= Threads);

    /// <summary>
    /// One sample, and a second one only when the first found a busy program: the scan itself keeps other programs busy
    /// for a moment (the virus scanner reads the files it opens), and the limit of half a thread is low. A program counts
    /// with the lower of its two shares, one that was gone or idle the second time does not count.
    /// </summary>
    public static async Task<IReadOnlyList<ProcessCpu>> SampleAsync(Func<Task<IReadOnlyList<ProcessCpu>>> sample, int threads)
    {
        var first = await sample().ConfigureAwait(false);
        if (!first.Any(p => IsBusy(p, threads))) return first;
        var second = (await sample().ConfigureAwait(false)).ToDictionary(p => p.Pid);
        return first
            .Where(p => second.TryGetValue(p.Pid, out var again) && again.Name == p.Name)
            .Select(p => p with { CpuShare = Math.Min(p.CpuShare, second[p.Pid].CpuShare) })
            .OrderByDescending(p => p.CpuShare).ToList();
    }
}
