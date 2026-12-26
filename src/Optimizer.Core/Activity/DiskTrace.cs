using System.Runtime.InteropServices;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Activity;

/// <summary>One completed disk read or write, the thread that issued it and the file it belongs to (0: none).</summary>
public readonly record struct DiskIoEvent(int DiskNumber, int Bytes, int ThreadId, bool Write, long FileKey);

/// <summary>
/// Bytes one thread read and wrote on one physical disk since the last drain. <paramref name="FilePid"/> is the process
/// that last read or wrote that file through the file system (0: none seen): Windows writes cached data and reads ahead
/// from its own threads, so for those bytes the file says which program they are for.
/// </summary>
public readonly record struct DiskIoTotal(int DiskNumber, int ThreadId, int FilePid, long ReadBytes, long WriteBytes);

/// <summary>
/// The payload of the kernel's DiskIo Read (10) and Write (11) events, class DiskIo_TypeGroup1
/// (https://learn.microsoft.com/windows/win32/etw/diskio-typegroup1): DiskNumber at 0, TransferSize at 8, FileObject
/// at 24, IssuingThreadId at 48 with 64 bit pointers (FileObject and Irp are pointers) or at 40 with 32 bit ones. The
/// FileObject value is the file's key, the value FileIo events carry as FileKey.
/// </summary>
public static class DiskIoPayload
{
    public static DiskIoEvent? Parse(ReadOnlySpan<byte> data, int opcode, bool pointer64)
    {
        if (opcode is not (10 or 11)) return null;
        var threadOffset = pointer64 ? 48 : 40;
        if (data.Length < threadOffset + 4) return null;
        var fileKey = pointer64 ? BitConverter.ToInt64(data.Slice(24, 8)) : BitConverter.ToUInt32(data.Slice(24, 4));
        return new DiskIoEvent(BitConverter.ToInt32(data[..4]), BitConverter.ToInt32(data.Slice(8, 4)),
            BitConverter.ToInt32(data.Slice(threadOffset, 4)), opcode == 11, fileKey);
    }
}

/// <summary>A program read (or wrote) the file with this key through the file system.</summary>
public readonly record struct FileIoEvent(long FileKey, bool Write);

/// <summary>
/// File system requests that say a program reads or writes a file. These events are logged by the program's own thread,
/// so their header names it. Read (67) and Write (68), class FileIo_ReadWrite
/// (https://learn.microsoft.com/windows/win32/etw/fileio-readwrite): Offset, IrpPtr and FileObject come first, so
/// FileKey is at 24 with 64 bit pointers and at 16 with 32 bit ones. SetInfo (69), class FileIo_Info
/// (https://learn.microsoft.com/windows/win32/etw/fileio-info): IrpPtr and FileObject, then FileKey at 16 or 8; it counts
/// as writing, because copies Windows makes inside the kernel issue no write requests of the program but it sets the
/// new file's size.
/// </summary>
public static class FileIoPayload
{
    public static FileIoEvent? Parse(ReadOnlySpan<byte> data, int opcode, bool pointer64)
    {
        var offset = (opcode, pointer64) switch
        {
            (67 or 68, true) => 24,
            (67 or 68, false) => 16,
            (69, true) => 16,
            (69, false) => 8,
            _ => -1,
        };
        var size = pointer64 ? 8 : 4;
        if (offset < 0 || data.Length < offset + size) return null;
        var key = pointer64 ? BitConverter.ToInt64(data.Slice(offset, 8)) : BitConverter.ToUInt32(data.Slice(offset, 4));
        return new FileIoEvent(key, opcode != 67);
    }
}

/// <summary>
/// Sums disk events per disk, thread and file owner between drains, and remembers which program last used each file.
/// Add and NoteFile are called from the trace thread, Drain from the reader.
/// </summary>
public sealed class DiskIoAccumulator
{
    /// <summary>Files remembered at most; past it the list starts over (a busy PC touches many files).</summary>
    private const int MaxFiles = 100_000;

    private readonly Lock _lock = new();
    private Dictionary<(int Disk, int Thread, int FilePid), (long Read, long Write)> _totals = [];
    private readonly Dictionary<long, int> _writers = [], _readers = [];

    /// <summary>
    /// A program read or wrote this file through the file system. Disk writes go to the last writer and disk reads to the
    /// last reader, so a virus scanner reading a new file is not blamed when Windows writes it out.
    /// </summary>
    public void NoteFile(FileIoEvent e, int pid)
    {
        if (e.FileKey == 0 || pid is 0 or 4) return; // the file system work of Windows itself (System) names no program
        lock (_lock)
        {
            var owners = e.Write ? _writers : _readers;
            if (owners.Count >= MaxFiles) owners.Clear();
            owners[e.FileKey] = pid;
        }
    }

    public void Add(DiskIoEvent e)
    {
        lock (_lock)
        {
            var filePid = e.FileKey != 0 && (e.Write ? _writers : _readers).TryGetValue(e.FileKey, out var owner) ? owner : 0;
            ref var total = ref CollectionsMarshal.GetValueRefOrAddDefault(_totals, (e.DiskNumber, e.ThreadId, filePid), out _);
            if (e.Write) total.Write += e.Bytes;
            else total.Read += e.Bytes;
        }
    }

    public IReadOnlyList<DiskIoTotal> Drain()
    {
        Dictionary<(int Disk, int Thread, int FilePid), (long Read, long Write)> totals;
        lock (_lock)
        {
            if (_totals.Count == 0) return [];
            totals = _totals;
            _totals = [];
        }
        return totals.Select(t => new DiskIoTotal(t.Key.Disk, t.Key.Thread, t.Key.FilePid, t.Value.Read, t.Value.Write)).ToList();
    }
}

/// <summary>Why the disk trace cannot run; <see cref="Exception.Message"/> is a Strings resource key.</summary>
public sealed class DiskTraceUnavailableException(string reasonKey) : Exception(reasonKey);

/// <summary>
/// A private trace session (<see cref="KernelTraceSession"/>) that receives disk read and write events and the file system's
/// read and write requests, so each disk's activity can be put down to the programs that cause it, including the cached
/// writes and read-ahead Windows does later from its own threads (matched through the file). It runs only while Live
/// readings are on.
/// </summary>
public sealed class DiskTrace : IDisposable
{
    public const string SessionName = "Tunero disk activity";

    private static readonly Guid SessionGuid = new("5b1f3c52-2d0e-4c8a-9f4e-7d3a1c6b8e21");

    private readonly DiskIoAccumulator _accumulator = new();
    private KernelTraceSession _session = null!;

    /// <summary>The trace stopped on its own (another tool stopped the session, for example): it delivers nothing any more.</summary>
    public bool Ended => _session.Ended;

    private DiskTrace() { }

    public static DiskTrace Start()
    {
        var trace = new DiskTrace();
        try
        {
            trace._session = KernelTraceSession.Start(new KernelTraceSettings(SessionName, SessionGuid, Etw.EventTraceFlagDiskIo | Etw.EventTraceFlagFileIoInit), trace.OnEvent);
        }
        catch (KernelTraceException ex)
        {
            throw new DiskTraceUnavailableException($"Activity_Trace{ex.Failure}");
        }
        return trace;
    }

    private void OnEvent(in KernelTraceEvent e)
    {
        if (e.Provider == Etw.DiskIoGuid)
        {
            if (DiskIoPayload.Parse(e.Data, e.Opcode, e.Pointer64) is { } io) _accumulator.Add(io);
        }
        else if (e.Provider == Etw.FileIoGuid && FileIoPayload.Parse(e.Data, e.Opcode, e.Pointer64) is { } file)
            _accumulator.NoteFile(file, e.ProcessId);
    }

    public IReadOnlyList<DiskIoTotal> Drain() => _accumulator.Drain();

    public void Dispose() => _session.Dispose();
}
