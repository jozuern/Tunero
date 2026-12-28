using System.Runtime.InteropServices;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Platform;

/// <summary>When the account of this session signed in. A start with fast startup is a new sign-in too, unlike the uptime.</summary>
public static class SignInTime
{
    /// <summary>Null when Windows does not say.</summary>
    public static DateTimeOffset? Read()
    {
        if (!Native.WTSQuerySessionInformation(IntPtr.Zero, Native.WtsCurrentSession, Native.WtsSessionInfo, out var buffer, out var size)) return null;
        try
        {
            return size < Marshal.SizeOf<Native.WTSINFO>() || Marshal.PtrToStructure<Native.WTSINFO>(buffer).LogonTime is not (> 0 and var at) ? null
                : DateTimeOffset.FromFileTime(at);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
        finally
        {
            Native.WTSFreeMemory(buffer);
        }
    }
}
