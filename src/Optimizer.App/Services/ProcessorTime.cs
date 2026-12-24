using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Optimizer.App.Services;

/// <summary>Processor time this app has used so far, for the timing run (--perf).</summary>
internal static class ProcessorTime
{
    public static TimeSpan OfProcess()
    {
        using var self = Process.GetCurrentProcess();
        return self.TotalProcessorTime;
    }

    public static TimeSpan OfThisThread() =>
        GetThreadTimes(GetCurrentThread(), out _, out _, out var kernel, out var user) ? TimeSpan.FromTicks(kernel + user) : TimeSpan.Zero;

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadTimes(nint thread, out long created, out long exited, out long kernel, out long user);
}
