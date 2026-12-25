using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Services;

/// <summary>
/// Developer aid for pictures: this PC's scan with parts of another PC in it (<see cref="DemoLaptop"/>, <see cref="SamplePc"/>),
/// and the real checks run on that. Reads what every scan reads and nothing else.
/// </summary>
internal sealed class SampleScan(IScanSource thisPc, Func<HardwareProfile, HardwareProfile> change) : IScanSource
{
    public string WindowsBuild => thisPc.WindowsBuild;

    public async Task<ScanResult> RunAsync(IProgress<string>? progress, HardwareProfile? previous, IReadOnlyList<ProcessCpu>? lastSample, StaleParts stale)
    {
        var scan = await thisPc.RunAsync(progress, previous, lastSample, stale).ConfigureAwait(false);
        var (profile, findings) = thisPc.WithSample(change(scan.Profile), null);
        return new ScanResult(profile, findings, null) { Late = LateHardware.With(scan.Late, change) };
    }

    public (HardwareProfile Profile, IReadOnlyList<Finding> Findings) WithSample(HardwareProfile scanned, IReadOnlyList<ProcessCpu>? sample) => thisPc.WithSample(scanned, sample);

    public Facts BuildFacts(HardwareProfile profile, IReadOnlyList<Finding> findings, IReadOnlySet<string> ignoredResults) => thisPc.BuildFacts(profile, findings, ignoredResults);

    public TweakRead ReadStates(HardwareProfile profile, IReadOnlyList<Finding> findings, IReadOnlySet<string> ignoredResults) => thisPc.ReadStates(profile, findings, ignoredResults);
}
