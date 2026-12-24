using System.Security.Cryptography;
using Optimizer.Core.Actions;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Measure;

/// <summary>One run to record.</summary>
/// <param name="Program">The exe name of the running game.</param>
/// <param name="Seconds">How long the run counts; the dropped beginning (<see cref="PresentMon.Beginning"/>) comes on top.</param>
/// <param name="Delay">Seconds until the recording starts: the time to go back to the game.</param>
public sealed record CaptureRequest(string Program, int Seconds, int Delay)
{
    public KnownLimits Limits { get; init; } = KnownLimits.None;

    /// <summary>Called when PresentMon has started, the moment its delay begins to count (from any thread).</summary>
    public Action? Started { get; init; }
}

/// <summary>PresentMon ended without recording: the trace could not start, its arguments were refused.</summary>
public sealed class CaptureFailedException(int exitCode) : Exception($"PresentMon ended with code {exitCode}")
{
    public int ExitCode { get; } = exitCode;
}

/// <summary>
/// Frame time capture with Intel PresentMon 2.6.0 (MIT), embedded and extracted to the app's data folder with a SHA-256
/// check. <see cref="FrameCapture"/> reads its file, <see cref="FrameAnalysis"/> turns it into the numbers of a run and
/// <see cref="RunComparer"/> compares sets of runs.
/// </summary>
public static class PresentMon
{
    public const string Version = "2.6.0";
    public const string Sha256 = "B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF";

    /// <summary>Recorded and thrown away: the start of the trace and of the scene would weigh on the slowest frames.</summary>
    public static readonly TimeSpan Beginning = TimeSpan.FromSeconds(1);

    /// <summary>Extracts the embedded exe if missing or modified. Returns its path.</summary>
    public static string Extract(string toolsFolder)
    {
        Directory.CreateDirectory(toolsFolder);
        var path = Path.Combine(toolsFolder, $"PresentMon-{Version}-x64.exe");
        if (File.Exists(path) && HashOf(path) == Sha256) return path;
        using (var resource = typeof(PresentMon).Assembly.GetManifestResourceStream("Tools.PresentMon.exe")
                              ?? throw new FileNotFoundException("PresentMon resource missing"))
        using (var file = File.Create(path))
        {
            resource.CopyTo(file);
        }
        if (HashOf(path) != Sha256)
        {
            File.Delete(path);
            throw new InvalidDataException("PresentMon hash mismatch");
        }
        return path;
    }

    private static string HashOf(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    /// <summary>Only plain executable names (game.exe) are passed to PresentMon.</summary>
    public static bool IsSafeProcessName(string name) =>
        name.Length is > 4 and < 128 && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        name.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or ' ' or '(' or ')');

    /// <summary>This app's own trace session: with PresentMon's default name, a capture would stop the one of another tool.</summary>
    private const string Session = "--session_name \"Tunero PresentMon\"";

    /// <summary>
    /// PresentMon's current metrics (no --v1_metrics, which leaves out display times, latency and the graphics card's share).
    /// The time counts from the end of the delay. Frame types and PC latency are there only for games and drivers that report them.
    /// </summary>
    public static string Arguments(string processName, string csv, int seconds, int delay) =>
        $"{Session} --process_name \"{processName}\" --output_file \"{csv}\"" + (delay > 0 ? $" --delay {delay}" : "") +
        $" --timed {seconds + (int)Beginning.TotalSeconds} --terminate_after_timed --stop_existing_session --no_console_stats --track_frame_type --track_pc_latency";

    /// <summary>
    /// Captures one run of the running game; null when it showed no frames. Needs administrator rights (ETW). PresentMon ends
    /// itself after the delay and the run; one that is still running <see cref="ToolTimeouts.CaptureGrace"/> later is ended
    /// (<see cref="TimeoutException"/>).
    /// </summary>
    public static async Task<FrameStats?> CaptureAsync(IProcessRunner processes, string exe, CaptureRequest request, string outputFolder, CancellationToken ct)
    {
        if (!IsSafeProcessName(request.Program)) throw new ArgumentException($"invalid process name {request.Program}");
        Directory.CreateDirectory(outputFolder);
        var csv = Path.Combine(outputFolder, $"capture-{DateTime.Now:yyyyMMdd-HHmmss}-{Path.GetFileNameWithoutExtension(request.Program)}.csv");
        // Held open without write or delete sharing from the hash check until the process has started, so the checked
        // file is the one that runs. The pinned hash already proves it is Intel's unmodified build; no signature check is needed on top.
        var hold = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            int code;
            var losses = new LossWarnings();
            try
            {
                if (Convert.ToHexString(SHA256.HashData(hold)) != Sha256) throw new InvalidDataException("PresentMon hash mismatch");
                code = await processes.RunAsync(exe, Arguments(request.Program, csv, request.Seconds, request.Delay),
                    TimeSpan.FromSeconds(request.Delay + request.Seconds) + Beginning + ToolTimeouts.CaptureGrace, ct, losses,
                    new RunOptions
                    {
                        Started = () =>
                        {
                            hold.Dispose();
                            request.Started?.Invoke();
                        },
                    });
            }
            catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
            {
                await StopSessionAsync(processes, exe);
                throw;
            }
            finally
            {
                hold.Dispose();
            }
            // It creates the file with the first frame, so no file after a normal end means: no frames.
            if (!File.Exists(csv))
            {
                Log.Warn("presentmon", $"no output (exit {code})");
                return code == 0 ? null : throw new CaptureFailedException(code);
            }
            return FrameCapture.Parse(File.ReadLines(csv)) is { } capture && FrameAnalysis.Summarize(capture.Without(Beginning), request.Limits) is { } stats
                ? stats with { LostEvents = losses.Any } : null;
        }
        finally
        {
            // Only the stats are kept; a CSV per capture would pile up in the data folder. A stopped or timed-out run
            // leaves a partial one too: PresentMon has ended by then (the runner waits for it), so it goes as well.
            try
            {
                if (File.Exists(csv)) File.Delete(csv);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn("presentmon", $"capture file not deleted: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Looks for the lines in which PresentMon says at its end that Windows dropped events ("warning: 3 ETW buffers were
    /// lost.", "warning: 12 overflowed present events detected."); its exit code does not tell.
    /// </summary>
    private sealed class LossWarnings : IProgress<string>
    {
        private volatile bool _any;
        public bool Any => _any;

        public void Report(string value)
        {
            if (!value.Contains("were lost", StringComparison.OrdinalIgnoreCase) && !value.Contains("overflowed", StringComparison.OrdinalIgnoreCase)) return;
            _any = true;
            Log.Warn("presentmon", value);
        }
    }

    /// <summary>
    /// Stops the trace session of a capture that was ended from outside. Windows keeps such a session when its program is
    /// gone, and the graphics events would go on being recorded, for nobody, until the next capture or restart.
    /// </summary>
    private static async Task StopSessionAsync(IProcessRunner processes, string exe)
    {
        try
        {
            using var hold = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (Convert.ToHexString(SHA256.HashData(hold)) != Sha256) throw new InvalidDataException("PresentMon hash mismatch");
            var code = await processes.RunAsync(exe, $"{Session} --terminate_existing_session", TimeSpan.FromSeconds(15), CancellationToken.None, null,
                new RunOptions { Started = hold.Dispose });
            Log.Debug("presentmon", $"trace session of the ended capture stopped (exit {code})");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            Log.Warn("presentmon", $"trace session of the ended capture not stopped: {ex.Message}");
        }
    }
}
