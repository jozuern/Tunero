using System.Runtime.InteropServices;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Platform;

/// <summary>
/// Privileges of this process's token, enabled only for the call that needs them: SeSystemEnvironment for the UEFI
/// variables (<see cref="FirmwareExtras"/>), SeRestore and SeBackup for loading registry hives (<see cref="HiveFile"/>,
/// <see cref="Media.OfflineImageRegistry"/>).
/// </summary>
internal static partial class TokenPrivileges
{
    private const uint TokenAdjustPrivileges = 0x0020, TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x2;

    /// <summary>
    /// Enables the privilege for the current process until the result is disposed, which puts back the state before
    /// (a privilege that was already on stays on). Null when the account does not hold it.
    /// </summary>
    internal static IDisposable? Enable(string name)
    {
        if (!Native.OpenProcessToken(Native.GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out var token)) return null;
        try
        {
            if (!LookupPrivilegeValue(null, name, out var luid)) return null;
            var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = SePrivilegeEnabled };
            var previous = new TOKEN_PRIVILEGES();
            if (!AdjustTokenPrivileges(token, false, ref tp, (uint)Marshal.SizeOf<TOKEN_PRIVILEGES>(), ref previous, out _)) return null;
            if (Marshal.GetLastPInvokeError() != 0) return null; // ERROR_NOT_ALL_ASSIGNED (1300) when the account lacks the privilege
            // "previous" lists the privilege only when this call changed it.
            return new PrivilegeScope(previous.PrivilegeCount == 1 ? previous : null);
        }
        finally
        {
            Native.CloseHandle(token);
        }
    }

    private sealed class PrivilegeScope(TOKEN_PRIVILEGES? before) : IDisposable
    {
        public void Dispose()
        {
            if (before is not { } state || !Native.OpenProcessToken(Native.GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out var token)) return;
            try
            {
                AdjustTokenPrivileges(token, false, ref state, 0, IntPtr.Zero, IntPtr.Zero);
            }
            finally
            {
                Native.CloseHandle(token);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TOKEN_PRIVILEGES { public uint PrivilegeCount; public long Luid; public uint Attributes; }

    [LibraryImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LookupPrivilegeValue(string? system, string name, out long luid);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustTokenPrivileges(IntPtr token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref TOKEN_PRIVILEGES state, uint length, IntPtr previous, IntPtr returnLength);

    [LibraryImport("advapi32.dll", EntryPoint = "AdjustTokenPrivileges", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustTokenPrivileges(IntPtr token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref TOKEN_PRIVILEGES state, uint length, ref TOKEN_PRIVILEGES previous, out uint returnLength);
}
