using System.Runtime.CompilerServices;

namespace Optimizer.App.Tests;

/// <summary>
/// Tests on <see cref="SingleThread"/> block their thread until they end, while what they test runs on the thread pool
/// (Task.Run, timers). With the test classes running side by side, those blocked threads left the pool too few for that
/// work, and it waited for the pool to add threads, about two a second: on a busy PC a run took two minutes instead of
/// ten seconds and tests hit their time limits. The pool starts with enough threads instead.
/// </summary>
internal static class ThreadPoolFloor
{
    [ModuleInitializer]
    internal static void Raise()
    {
        ThreadPool.GetMinThreads(out var workers, out var io);
        ThreadPool.SetMinThreads(Math.Max(workers, 4 * Environment.ProcessorCount), io);
    }
}
