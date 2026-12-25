using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Platform;

namespace Optimizer.App.Services;

/// <summary>
/// Developer aid (--results-demo with --screenshot): this PC's scan, with the parts replaced that need a visit to the BIOS,
/// and the real checks run on that. A picture of the Overview then shows results a well set up PC does not have.
/// </summary>
internal static class SamplePc
{
    internal static HardwareProfile Of(HardwareProfile p) => p with
    {
        Cpu = p.Cpu is { } cpu ? cpu with { Name = "AMD Ryzen 7 7700X 8-Core Processor", Vendor = Vendor.Amd, Family = 0x19, Model = 0x61, Socket = "AM5" } : null,
        Memory = new MemoryInfo(32L << 30,
        [
            new(16L << 30, 4800, 4800, "F5-6000J3038F16G", "G.Skill", "DIMM_A2", "BANK 1", 34, 9),
            new(16L << 30, 4800, 4800, "F5-6000J3038F16G", "G.Skill", "DIMM_B2", "BANK 3", 34, 9),
        ]),
        Gpus = p.Gpus?.Select(g => g.Kind == GpuKind.Discrete ? g with { LargestBarBytes = 256L << 20 } : g).ToList(),
        Firmware = p.Firmware is { } fw ? fw with
        {
            IsUefi = true, SecureBoot = TriState.No, TpmPresent = TriState.No, TpmReady = TriState.No,
            BoardManufacturer = "ASUSTeK COMPUTER INC.", BoardProduct = "ROG STRIX B650E-F GAMING WIFI", BiosVersion = "1222", BiosDate = new DateTime(2023, 2, 24),
            SystemDiskPartitionStyle = PartitionStyle.Gpt, SystemDriveEncryption = DriveEncryption.On,
        } : null,
        Extras = p.Extras is { } extras ? extras with { Virtualization = new VirtualizationInfo(false, true, false) } : null,
    };
}
