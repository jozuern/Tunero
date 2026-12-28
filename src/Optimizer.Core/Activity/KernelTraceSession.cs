using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Optimizer.Core.Interop;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Activity;

/// <summary>One event of a kernel trace, valid only inside the handler.</summary>
internal readonly ref struct KernelTraceEvent
{
    public required Guid Provider { get; init; }
    public required int Opcode { get; init; }
    public required bool Pointer64 { get; init; }
    public required int ProcessId { get; init; }

    /// <summary>Performance counter ticks with <see cref="KernelTraceSettings.CounterTime"/>, else Windows' file time.</summary>
    public required long Time { get; init; }

    public required int Processor { get; init; }
    public required ReadOnlySpan<byte> Data { get; init; }
}

/// <summary>Called on the trace's own thread for every event.</summary>
internal delegate void KernelTraceHandler(in KernelTraceEvent e);

/// <param name="Name">Start of the session's name; the process id follows it.</param>
/// <param name="Flags">EnableFlags of EVENT_TRACE_PROPERTIES: the kinds of events.</param>
internal sealed record KernelTraceSettings(string Name, uint Flags)
{
    public uint BufferKb { get; init; } = 64;
    public uint MinBuffers { get; init; } = 4;
    public uint MaxBuffers { get; init; } = 32;

    /// <summary>Events keep the performance counter's ticks instead of a time of day.</summary>
    public bool CounterTime { get; init; }
}

internal enum KernelTraceFailure { Denied, Busy, Failed }

internal sealed class KernelTraceException(KernelTraceFailure failure) : Exception(failure.ToString())
{
    public KernelTraceFailure Failure { get; } = failure;
}

/// <summary>What Windows could not record or hand over.</summary>
public readonly record struct TraceLoss(uint Events, uint Buffers)
{
    public bool Any => Events > 0 || Buffers > 0;
}

/// <param name="Complete">Every recorded event was read: the numbers of a trace that was cut off are too low.</param>
/// <param name="Read">The reading thread is done: the handler is not called any more.</param>
/// <param name="ReadTime">Processor time of the thread that read the events.</param>
internal sealed record KernelTraceEnd(TraceLoss Loss, bool Complete, bool Read, TimeSpan ReadTime);

/// <summary>
/// A private real-time trace session of the kernel's events. A system logger session (Windows 8 and later) does not take the
/// single "NT Kernel Logger" slot that Process Monitor and the Windows Performance Recorder use. Each copy of the app names
/// its session after its process ("Tunero disk activity 1234"), so a copy in another user's session never stops this one; a
/// session left behind by a crash carries a process ID that no longer runs and is stopped before a new one starts and at
/// the next start of the app (<see cref="StopLeftovers()"/>).
/// </summary>
internal sealed unsafe class KernelTraceSession : IDisposable
{
    /// <summary>The kinds of session this app starts, by the start of their name.</summary>
    private static readonly string[] Names = [DiskTrace.SessionName, Measure.DriverDelayMeasurement.SessionName];

    /// <summary>Sessions listed at most when leftovers are looked for (Windows runs at most 64 at a time).</summary>
    private const int MaxSessions = 64;

    private readonly KernelTraceHandler _handler;
    private readonly KernelTraceSettings _settings;
    private readonly string _name;
    private GCHandle _self;
    private ulong _traceHandle = Etw.InvalidProcessTraceHandle;

    /// <summary>
    /// The session was started; it is stopped by its own name (the process ID makes it unique), never by handle: a handle
    /// is a logger ID that Windows hands to the next session once this one is stopped from outside.
    /// </summary>
    private bool _started;
    private Thread? _thread;

    /// <summary>Windows keeps a session when its program ends, so closing the app in the middle has to stop it.</summary>
    private readonly AtExit _open;
    private int _disposed, _stopping, _ended, _failed;
    private long _readTime;

    /// <summary>The trace stopped on its own (another tool stopped the session, for example): it delivers nothing any more.</summary>
    public bool Ended => Volatile.Read(ref _ended) != 0 || Volatile.Read(ref _failed) != 0;

    private KernelTraceSession(KernelTraceSettings settings, KernelTraceHandler handler, string name)
    {
        (_settings, _handler, _name, _started) = (settings, handler, name, true);
        _open = new AtExit(Close);
    }

    public static string OwnName(string prefix) => $"{prefix} {Environment.ProcessId}";

    /// <summary>Starts the session and reads its events. Needs administrator rights.</summary>
    /// <exception cref="KernelTraceException">Windows does not start it.</exception>
    public static KernelTraceSession Start(KernelTraceSettings settings, KernelTraceHandler handler)
    {
        if (!Environment.Is64BitProcess) throw new KernelTraceException(KernelTraceFailure.Failed);
        var name = OwnName(settings.Name);
        // A reused process ID: the name is ours, whoever had it before is gone.
        Stop(name);
        StopLeftovers(settings.Name);
        fixed (byte* p = Properties(settings))
        {
            var error = Etw.StartTrace(out _, name, p);
            if (error != 0)
            {
                Log.Warn("activity", $"{settings.Name} trace not started: {error}");
                throw new KernelTraceException(error switch
                {
                    Etw.ErrorAccessDenied => KernelTraceFailure.Denied,
                    Etw.ErrorNoSystemResources => KernelTraceFailure.Busy,
                    _ => KernelTraceFailure.Failed,
                });
            }
        }
        var trace = new KernelTraceSession(settings, handler, name);
        try
        {
            trace.Open();
        }
        catch
        {
            trace.Dispose();
            throw;
        }
        return trace;
    }

    private void Open()
    {
        _self = GCHandle.Alloc(this);
        fixed (char* name = _name)
        {
            var logfile = new Etw.EVENT_TRACE_LOGFILEW
            {
                LoggerName = name,
                ProcessTraceMode = Etw.ProcessTraceModeRealTime | Etw.ProcessTraceModeEventRecord | (_settings.CounterTime ? Etw.ProcessTraceModeRawTimestamp : 0),
                EventRecordCallback = (IntPtr)(delegate* unmanaged[Stdcall]<byte*, void>)&OnEvent,
                Context = GCHandle.ToIntPtr(_self),
            };
            _traceHandle = Etw.OpenTrace(&logfile);
        }
        if (_traceHandle == Etw.InvalidProcessTraceHandle)
        {
            Log.Warn("activity", $"{_settings.Name} trace not opened: {Marshal.GetLastPInvokeError()}");
            throw new KernelTraceException(KernelTraceFailure.Failed);
        }
        var handle = _traceHandle;
        _thread = new Thread(() =>
        {
            var h = handle;
            var error = Etw.ProcessTrace(&h, 1, IntPtr.Zero, IntPtr.Zero);
            if (Native.GetThreadTimes(Native.GetCurrentThread(), out _, out _, out var kernel, out var user)) Volatile.Write(ref _readTime, kernel + user);
            if (Volatile.Read(ref _disposed) != 0 || Volatile.Read(ref _stopping) != 0) return;
            Volatile.Write(ref _ended, 1);
            Log.Warn("activity", $"{_settings.Name} trace ended: {error}");
        }) { IsBackground = true, Name = _settings.Name };
        _thread.Start();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnEvent(byte* record)
    {
        var context = *(IntPtr*)(record + Etw.RecordUserContext);
        if (context == IntPtr.Zero || GCHandle.FromIntPtr(context).Target is not KernelTraceSession trace) return;
        if (Volatile.Read(ref trace._failed) != 0) return;
        var flags = *(ushort*)(record + Etw.RecordFlags);
        try
        {
            trace._handler(new KernelTraceEvent
            {
                Provider = *(Guid*)(record + Etw.RecordProviderId),
                Opcode = record[Etw.RecordOpcode],
                Pointer64 = (flags & Etw.EventHeaderFlag32BitHeader) == 0,
                ProcessId = *(int*)(record + Etw.RecordProcessId),
                Time = *(long*)(record + Etw.RecordTimeStamp),
                Processor = (flags & Etw.EventHeaderFlagProcessorIndex) != 0 ? *(ushort*)(record + Etw.RecordProcessor) : record[Etw.RecordProcessor],
                Data = new ReadOnlySpan<byte>(*(byte**)(record + Etw.RecordUserData), *(ushort*)(record + Etw.RecordUserDataLength)),
            });
        }
        catch (Exception ex)
        {
            // Windows called this: an exception that leaves it ends the app. What was read so far is not the whole any more.
            Volatile.Write(ref trace._failed, 1);
            Log.Error("activity", $"{trace._settings.Name} trace not readable", ex);
        }
    }

    /// <summary>
    /// Ends the session and reads what is still in its buffers, at most <paramref name="wait"/> long. Windows says at the
    /// stop how many events it lost.
    /// </summary>
    public KernelTraceEnd Finish(TimeSpan wait)
    {
        Volatile.Write(ref _stopping, 1);
        var loss = Stop(_name);
        _started = false;
        var read = _thread?.Join(wait) ?? true;
        var end = new KernelTraceEnd(loss ?? default, Complete: loss is not null && read && !Ended && Volatile.Read(ref _failed) == 0, read, TimeSpan.FromTicks(Volatile.Read(ref _readTime)));
        Dispose();
        return end;
    }

    /// <summary>
    /// Stops a session by its name; no error when there is none. Also for the session of a PresentMon that this app started
    /// (<see cref="Measure.PresentMon.StopSession"/>).
    /// </summary>
    /// <returns>What the session lost; null when there was none or Windows did not stop it.</returns>
    internal static TraceLoss? Stop(string name)
    {
        var buffer = Properties(null);
        fixed (byte* p = buffer)
        {
            var error = Etw.ControlTrace(0, name, p, Etw.EventTraceControlStop);
            if (error == 0) return new TraceLoss(BitConverter.ToUInt32(buffer, 88), BitConverter.ToUInt32(buffer, 96) + BitConverter.ToUInt32(buffer, 100)); // EventsLost, LogBuffersLost, RealTimeBuffersLost
            if (error != Etw.ErrorWmiInstanceNotFound) Log.Warn("activity", $"trace session {name} not stopped: {error}");
            return null;
        }
    }

    /// <summary>
    /// What a copy of the app that crashed or was ended left running, of every kind: a session goes on without a reader until
    /// somebody stops it or Windows restarts. Needs administrator rights, as starting one does.
    /// </summary>
    public static void StopLeftovers()
    {
        foreach (var name in Names) StopLeftovers(name);
    }

    private static void StopLeftovers(string prefix)
    {
        foreach (var name in SessionNames().Where(n => IsLeftover(n, prefix, OwnName(prefix), ProcessRuns)))
        {
            Log.Info("activity", $"stopping {name}, whose process is gone");
            Stop(name);
        }
    }

    /// <summary>
    /// A session of this app that no running process owns. The plain name older versions used is left alone: a running
    /// older copy could own it.
    /// </summary>
    internal static bool IsLeftover(string session, string prefix, string own, Func<int, bool> runs) =>
        session != own
        && session.StartsWith(prefix + " ", StringComparison.Ordinal)
        && int.TryParse(session.AsSpan(prefix.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var pid)
        && !runs(pid);

    private static bool ProcessRuns(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (ArgumentException)
        {
            return false; // no process with that ID
        }
        catch (Exception)
        {
            return true; // cannot tell: the session stays
        }
    }

    /// <summary>The names of the trace sessions that run now (QueryAllTracesW); empty when they cannot be listed.</summary>
    private static List<string> SessionNames()
    {
        const int nameBytes = 2048;
        const int entry = Etw.PropertiesSize + 2 * nameBytes;
        var buffer = new byte[entry * MaxSessions];
        for (var i = 0; i < MaxSessions; i++)
        {
            var span = buffer.AsSpan(i * entry, entry);
            BitConverter.TryWriteBytes(span[0..], entry);                                   // Wnode.BufferSize
            BitConverter.TryWriteBytes(span[112..], (uint)(Etw.PropertiesSize + nameBytes)); // LogFileNameOffset
            BitConverter.TryWriteBytes(span[116..], (uint)Etw.PropertiesSize);               // LoggerNameOffset
        }
        var names = new List<string>();
        fixed (byte* start = buffer)
        {
            var pointers = stackalloc byte*[MaxSessions];
            for (var i = 0; i < MaxSessions; i++) pointers[i] = start + i * entry;
            var error = Etw.QueryAllTraces(pointers, MaxSessions, out var count);
            if (error is not (0 or Etw.ErrorMoreData))
            {
                Log.Warn("activity", $"trace sessions not listed: {error}");
                return names;
            }
            for (var i = 0; i < Math.Min(count, (uint)MaxSessions); i++)
            {
                var offset = *(uint*)(pointers[i] + 116);
                if (offset is 0 or >= entry - 2) continue;
                // Bounded read: the name ends at its terminating zero or at the end of its room.
                var room = new ReadOnlySpan<char>(pointers[i] + offset, (int)((entry - offset) / 2));
                var end = room.IndexOf('\0');
                names.Add(new string(end < 0 ? room : room[..end]));
            }
        }
        return names;
    }

    /// <summary>EVENT_TRACE_PROPERTIES followed by room for the session name (offsets in the comments); without settings to stop one.</summary>
    internal static byte[] Properties(KernelTraceSettings? start)
    {
        var buffer = new byte[Etw.PropertiesSize + 2048];
        var span = buffer.AsSpan();
        BitConverter.TryWriteBytes(span[0..], buffer.Length);                 // Wnode.BufferSize
        if (start is not null)
        {
            // A new id for every session: Windows' own would mean its one NT Kernel Logger, and with a fixed one a second copy
            // of the app is refused (183, already exists) while the first records (seen in the test VM, 2026-12-26).
            Guid.NewGuid().TryWriteBytes(span[24..]);                          // Wnode.Guid
            BitConverter.TryWriteBytes(span[40..], 1u);                        // Wnode.ClientContext: QueryPerformanceCounter
            BitConverter.TryWriteBytes(span[44..], Etw.WnodeFlagTracedGuid);  // Wnode.Flags
            BitConverter.TryWriteBytes(span[48..], start.BufferKb);            // BufferSize (KB)
            BitConverter.TryWriteBytes(span[52..], start.MinBuffers);          // MinimumBuffers
            BitConverter.TryWriteBytes(span[56..], start.MaxBuffers);          // MaximumBuffers
            BitConverter.TryWriteBytes(span[64..], Etw.EventTraceRealTimeMode | Etw.EventTraceSystemLoggerMode); // LogFileMode
            BitConverter.TryWriteBytes(span[68..], 1u);                        // FlushTimer (seconds)
            BitConverter.TryWriteBytes(span[72..], start.Flags);               // EnableFlags
        }
        BitConverter.TryWriteBytes(span[116..], (uint)Etw.PropertiesSize);     // LoggerNameOffset
        return buffer;
    }

    public void Dispose() => _open.Dispose();

    private void Close()
    {
        Volatile.Write(ref _disposed, 1);
        // By name: after an outside stop the handle may belong to another program's session by now.
        if (_started) Stop(_name);
        if (_traceHandle != Etw.InvalidProcessTraceHandle) Etw.CloseTrace(_traceHandle);
        // The callback reads the handle until ProcessTrace returns: a thread that did not end keeps it (a small leak, no crash).
        if ((_thread?.Join(TimeSpan.FromSeconds(2)) ?? true) && _self.IsAllocated) _self.Free();
    }
}
