using System.Globalization;
using System.Text;
using Optimizer.Core.Docs;

namespace Optimizer.Core.Measure;

/// <summary>The sentences of a measurement of driver delays, in English and German.</summary>
public static class DriverDelayText
{
    /// <summary>
    /// Windows' files that call the routines of other drivers, so that a long call there can be another driver's: the
    /// framework calls the interrupt routines of its drivers, NDIS those of network adapters, Storport those of storage
    /// adapters and the graphics kernel those of graphics drivers (Microsoft: Servicing an Interrupt; MINIPORT_INTERRUPT_DPC;
    /// HW_DPC_ROUTINE; DXGKDDI_DPC_ROUTINE).
    /// </summary>
    private static readonly Dictionary<string, string> HostFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Wdf01000.sys"] = "driverDelay.host.framework",
        ["ndis.sys"] = "driverDelay.host.network",
        ["storport.sys"] = "driverDelay.host.storage",
        ["dxgkrnl.sys"] = "driverDelay.host.graphics",
    };

    public static string Failure(DriverDelayFailure failure, string lang) => Labels.Current.Get(lang, $"driverDelay.failure.{failure}");

    /// <summary>What the measurement says, in whole sentences.</summary>
    public static string Verdict(DriverDelayResult r, string lang)
    {
        var text = Labels.Current.Get(lang, $"driverDelay.verdict.{r.Verdict}");
        return r.Verdict switch
        {
            DriverDelayVerdict.WithinGuidance => Format(lang, text, r.Calls, DriverDelays.DpcLimitUs, DriverDelays.IsrLimitUs),
            DriverDelayVerdict.SomeLonger when r.Longest is var (driver, kind) =>
                Format(lang, text, r.LongCalls, r.Calls, DriverDelays.DpcLimitUs, DriverDelays.IsrLimitUs, Math.Round(driver.Of(kind).LongestUs), Name(driver, lang)),
            DriverDelayVerdict.EventsLost => Format(lang, text, r.Run.Loss.Events, r.Run.Loss.Buffers),
            _ => text,
        };
    }

    /// <summary>What the measurement itself took, as far as it can be told.</summary>
    public static string Cost(DriverDelayResult r, string lang)
    {
        var seconds = r.Run.Measured.TotalSeconds;
        return Format(lang, Labels.Current.Get(lang, "driverDelay.cost"),
            seconds > 0 ? 100 * r.Run.ReadTime.TotalSeconds / (seconds * r.Run.Processors) : 0, seconds > 0 ? r.Calls / seconds : 0);
    }

    /// <summary>For a file of Windows that runs other drivers' routines: whose. Null for every other driver.</summary>
    public static string? Hosts(DriverDelay driver, string lang) => HostFiles.TryGetValue(driver.File.Name, out var key) ? Labels.Current.Get(lang, key) : null;

    public static string Name(DriverDelay driver, string lang) =>
        driver.File.Name.Length > 0 ? driver.File.Name : Labels.Current.Get(lang, "driverDelay.unassigned");

    /// <summary>The whole result as text.</summary>
    public static string Report(DriverDelayResult r, string lang)
    {
        var text = new StringBuilder();
        text.AppendLine(Verdict(r, lang)).AppendLine(Cost(r, lang));
        foreach (var d in r.Unassigned is { } rest ? r.Drivers.Append(rest) : r.Drivers)
        {
            text.AppendLine().AppendLine(string.Join(", ", new[] { Name(d, lang), d.File.Description, d.File.Vendor }.Where(s => s is not null)));
            foreach (var kind in Enum.GetValues<DriverCallKind>())
                if (d.Of(kind) is { Count: > 0 } s)
                    text.AppendLine(Format(lang, Labels.Current.Get(lang, $"driverDelay.row.{kind}"), s.Count, s.TotalUs / 1000, s.LongestUs, s.Over));
            text.AppendLine(Format(lang, Labels.Current.Get(lang, "driverDelay.row.share"), 100 * d.ShareOfProcessorTime));
            if (Hosts(d, lang) is { } hosts) text.AppendLine(hosts);
        }
        return text.ToString();
    }

    private static string Format(string lang, string text, params object[] values) =>
        string.Format(CultureInfo.GetCultureInfo(lang == "de" ? "de-DE" : "en-US"), text, values);
}
