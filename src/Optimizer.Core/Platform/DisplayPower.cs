using System.Runtime.InteropServices;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Platform;

/// <summary>
/// Whether Windows has turned the screens off (GUID_CONSOLE_DISPLAY_STATE). A graphics driver answers questions about a
/// sleeping display with zeros, which would read as "this monitor cannot do it".
/// </summary>
public static class DisplayPower
{
    private static readonly Guid ConsoleDisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");
    private const uint DeviceNotifyCallback = 2;
    private const uint DisplayOff = 0;

    // POWERBROADCAST_SETTING: GUID PowerSetting, DWORD DataLength, UCHAR Data[].
    private const int OffDataLength = 16, OffData = 20;

    private static readonly Lock Gate = new();
    private static readonly ManualResetEventSlim Answered = new();
    private static int _state = -1;

    // Kept in a field: Windows calls it from its own thread, also while the registration is being removed.
    private static readonly Native.PowerSettingCallback Callback = OnChanged;

    /// <summary>True when the screens are off, false when they are on or dimmed, null when Windows did not say.</summary>
    public static bool? ScreensOff()
    {
        lock (Gate)
        {
            _state = -1;
            Answered.Reset();
            try
            {
                var parameters = new Native.DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS { Callback = Marshal.GetFunctionPointerForDelegate(Callback) };
                if (Native.PowerSettingRegisterNotification(in ConsoleDisplayState, DeviceNotifyCallback, in parameters, out var handle) != 0) return null;
                try
                {
                    // Windows reports the current state right after the registration.
                    if (!Answered.Wait(TimeSpan.FromSeconds(1))) return null;
                }
                finally
                {
                    _ = Native.PowerSettingUnregisterNotification(handle);
                }
                return Volatile.Read(ref _state) == DisplayOff;
            }
            catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
            {
                return null;
            }
        }
    }

    private static uint OnChanged(IntPtr context, uint type, IntPtr setting)
    {
        if (setting != IntPtr.Zero && Marshal.PtrToStructure<Guid>(setting) == ConsoleDisplayState && Marshal.ReadInt32(setting, OffDataLength) >= sizeof(int))
        {
            Volatile.Write(ref _state, Marshal.ReadInt32(setting, OffData));
            Answered.Set();
        }
        return 0;
    }
}
