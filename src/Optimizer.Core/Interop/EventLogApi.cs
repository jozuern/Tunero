using System.Runtime.InteropServices;

namespace Optimizer.Core.Interop;

/// <summary>The Windows Event Log API (winevt.h), the reading half only.</summary>
internal static partial class EventLogApi
{
    internal const uint QueryChannelPath = 0x1, QueryForwardDirection = 0x100, QueryReverseDirection = 0x200;
    internal const uint RenderEventXml = 1;
    internal const int ErrorNoMoreItems = 259, ErrorInsufficientBuffer = 122;

    [LibraryImport("wevtapi.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    internal static partial IntPtr EvtQuery(IntPtr session, string path, string query, uint flags);

    [LibraryImport("wevtapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool EvtNext(IntPtr resultSet, uint size, [Out] IntPtr[] events, uint timeout, uint flags, out uint returned);

    [LibraryImport("wevtapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool EvtRender(IntPtr context, IntPtr fragment, uint flags, uint bufferSize, [Out] byte[]? buffer, out uint used, out uint properties);

    [LibraryImport("wevtapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool EvtClose(IntPtr handle);
}
