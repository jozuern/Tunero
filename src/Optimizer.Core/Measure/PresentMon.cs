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
    private const string SessionName = "Tunero PresentMon";

    private const string Session = $"--session_name \"{SessionName}\"";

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
        if (!IsSafeProcessName(request.Program)) throw new ArgumentException($"invalid process name \"{request.Program}\"");
        Directory.CreateDirectory(outputFolder);
        DeleteLeftovers(outputFolder);
        var csv = FileFor(outputFolder, request.Program);
        try
        {
            var (code, lost) = await RunCheckedAsync(processes, exe, Arguments(request.Program, csv, request.Seconds, request.Delay),
                TimeSpan.FromSeconds(request.Delay + request.Seconds) + Beginning + ToolTimeouts.CaptureGrace, request.Started, ct);
            // It creates the file with the first frame, so no file after a normal end means: no frames.
            if (!File.Exists(csv))
            {
                Log.Warn("presentmon", $"no output (exit {code})");
                return code == 0 ? null : throw new CaptureFailedException(code);
            }
            return FrameCapture.Parse(File.ReadLines(csv)) is { } capture && FrameAnalysis.Summarize(capture.Without(Beginning), request.Limits) is { } stats
                ? stats with { LostEvents = lost } : null;
        }
        finally
        {
            // Only the stats are kept; a CSV per capture would pile up in the data folder. A stopped or timed-out run
            // leaves a partial one too: PresentMon has ended by then (the runner waits for it), so it goes as well.
            DeleteFile(csv);
        }
    }

    /// <summary>Runs the embedded build and nothing else; a run ended from outside (Stop, the time limit) takes its trace session with it.</summary>
    /// <returns>Its exit code, and whether Windows dropped events.</returns>
    private static async Task<(int Code, bool Lost)> RunCheckedAsync(IProcessRunner processes, string exe, string arguments, TimeSpan timeout, Action? started, CancellationToken ct)
    {
        // Held open without write or delete sharing from the hash check until the process has started, so the checked
        // file is the one that runs. The pinned hash already proves it is Intel's unmodified build; no signature check is needed on top.
        var hold = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
        var losses = new LossWarnings();
        try
        {
            if (Convert.ToHexString(SHA256.HashData(hold)) != Sha256) throw new InvalidDataException("PresentMon hash mismatch");
            var code = await processes.RunAsync(exe, arguments, timeout, ct, losses, new RunOptions
            {
                Started = () =>
                {
                    hold.Dispose();
                    started?.Invoke();
                },
            });
            return (code, losses.Any);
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
    }

    // ---------------- A recording for the play check ----------------

    /// <summary>
    /// For the play check: the moments on the PC's own counter, which its other readings use too, and nothing about the
    /// inputs, which it does not look at. PresentMon also ends when the game does.
    /// </summary>
    public static string RecordArguments(string processName, string csv, int seconds, int delay) =>
        $"{Arguments(processName, csv, seconds, delay)} --qpc_time --no_track_input --terminate_on_proc_exit";

    /// <summary>How long PresentMon may take to end after its trace session was stopped, before it is ended.</summary>
    internal static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Records the running game and keeps what was recorded when it is stopped early: once its trace session is gone,
    /// PresentMon writes the rest of its file and ends (its main and consumer thread, version 2.6.0). Null when there were no frames.
    /// </summary>
    /// <param name="stopSession">Stops the trace session (<see cref="StopSession"/>).</param>
    public static async Task<RecordedFrames?> RecordAsync(IProcessRunner processes, string exe, FramePart part, string outputFolder, Action stopSession, CancellationToken stop)
    {
        if (!IsSafeProcessName(part.Program)) throw new ArgumentException($"invalid process name \"{part.Program}\"");
        Directory.CreateDirectory(outputFolder);
        DeleteLeftovers(outputFolder);
        var csv = FileFor(outputFolder, part.Program);
        using var end = new CancellationTokenSource();
        using var watching = new CancellationTokenSource();
        var full = false;
        void Stop()
        {
            stopSession();
            try
            {
                end.CancelAfter(StopGrace);
            }
            catch (ObjectDisposedException)
            {
                // It ended by itself at the same moment.
            }
        }
        async Task WatchSizeAsync()
        {
            while (!full)
            {
                await Task.Delay(part.SizeGlance, watching.Token);
                full = new FileInfo(csv) is { Exists: true } file && file.Length > part.MaxBytes;
            }
            Log.Info("presentmon", $"recording ended at {part.MaxBytes} bytes");
            Stop();
        }
        var size = WatchSizeAsync();
        try
        {
            var (code, lost) = (0, false);
            await using (stop.Register(() => Task.Run(Stop, CancellationToken.None)))
            {
                try
                {
                    var seconds = (int)Math.Ceiling(part.Length.TotalSeconds);
                    (code, lost) = await RunCheckedAsync(processes, exe, RecordArguments(part.Program, csv, seconds, part.Delay),
                        TimeSpan.FromSeconds(part.Delay + seconds) + Beginning + ToolTimeouts.CaptureGrace, part.Started, end.Token);
                }
                catch (OperationCanceledException)
                {
                    Log.Warn("presentmon", "did not end with its trace session and was ended; the rows it had written are used");
                }
            }
            if (!File.Exists(csv))
            {
                Log.Warn("presentmon", $"no output (exit {code})");
                // 6: the trace could not start. A recording that was stopped before its first frame is no failure.
                return code == 0 || stop.IsCancellationRequested ? null : throw new CaptureFailedException(code);
            }
            return FrameCapture.Parse(File.ReadLines(csv))?.Without(Beginning) is { Frames.Count: > 0 } capture ? new RecordedFrames(capture, lost, full) : null;
        }
        finally
        {
            await watching.CancelAsync();
            try
            {
                await size;
            }
            catch (OperationCanceledException)
            {
                // The usual end: the recording was over first.
            }
            DeleteFile(csv);
        }
    }

    /// <summary>
    /// Stops the trace session of a recording (needs administrator rights, and is over at once). Whatever happens to Tunero,
    /// a recording also ends by itself: PresentMon knows its length.
    /// </summary>
    public static void StopSession() => Activity.KernelTraceSession.Stop(SessionName);

    private static string FileFor(string folder, string program) =>
        Path.Combine(folder, $"capture-{DateTime.Now:yyyyMMdd-HHmmss}-{Path.GetFileNameWithoutExtension(program)}.csv");

    /// <summary>What a Tunero that was closed or crashed during a recording left there; a file still in use stays.</summary>
    private static void DeleteLeftovers(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "capture-*.csv").ToList()) DeleteFile(file);
    }

    private static void DeleteFile(string csv)
    {
        try
        {
            if (File.Exists(csv)) File.Delete(csv);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("presentmon", $"capture file not deleted: {ex.Message}");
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
