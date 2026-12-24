using System.Buffers.Binary;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Platform;

/// <summary>SYSTEM_BATTERY_STATE: whether the PC is plugged in and what its battery does at this moment.</summary>
/// <param name="RateMw">Below 0 while the battery is drained; null when the battery does not report it.</param>
public sealed record BatteryState(bool PluggedIn, bool Discharging, int? RateMw)
{
    /// <summary>
    /// The battery is drained although the PC is plugged in: the power supply delivers less than the PC uses. Windows has
    /// the word "Inadequate" for such a supply (PowerSupplyStatus).
    /// </summary>
    public bool SupplyTooWeak => PluggedIn && Discharging && RateMw is null or < 0;

    /// <summary>Null on a PC without a battery and when Windows does not answer.</summary>
    public static BatteryState? Read()
    {
        var buffer = new byte[32];
        return Native.CallNtPowerInformation(Native.SystemBatteryState, IntPtr.Zero, 0, buffer, (uint)buffer.Length) == 0 ? Parse(buffer) : null;
    }

    internal static BatteryState? Parse(ReadOnlySpan<byte> state)
    {
        if (state.Length < 32 || state[1] == 0) return null;
        var rate = BinaryPrimitives.ReadInt32LittleEndian(state[16..]);
        // More than a kilowatt is no reading: drivers that do not know the rate fill in the smallest number.
        return new BatteryState(state[0] != 0, state[3] != 0, Math.Abs((long)rate) <= 1_000_000 ? rate : null);
    }
}
