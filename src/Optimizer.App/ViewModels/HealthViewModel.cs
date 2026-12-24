using System.Collections.ObjectModel;
using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Platform;

namespace Optimizer.App.ViewModels;

public sealed record DiskRow(string Name, string Health, string Status, string Details)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Name;
}

/// <summary>Health: the condition of this PC's drives.</summary>
public sealed class HealthViewModel(IPageHost owner) : PageViewModel(owner)
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Health];

    /// <summary>The disk rows come from the scan result: built again after every scan.</summary>
    protected override bool UsesProfile => true;

    protected override void ProfileUpdated() => BuildDisks();

    public ObservableCollection<DiskRow> Disks { get; } = [];

    protected override Task LoadAsync()
    {
        BuildDisks();
        return Task.CompletedTask;
    }

    internal void BuildDisks()
    {
        Disks.Clear();
        var lang = Lang;
        // The scan reads the reliability counters; run elevated, a drive without them simply reports none (USB
        // enclosures, card readers, virtual disks), so only a scan without administrator rights points to them.
        var elevated = Owner.Profile?.Elevation?.IsElevated ?? DataPaths.ProcessIsElevated;
        foreach (var d in Owner.Profile?.Extras?.DiskHealth ?? [])
        {
            var details = new List<string>();
            if (d.TemperatureC is { } t) details.Add($"{Labels.Current.Get(lang, "fact.diskTemperature")}: {t} °C");
            if (d.WearPercent is { } w) details.Add($"{Labels.Current.Get(lang, "fact.diskWear")}: {w} %");
            if (d.PowerOnHours is { } h) details.Add($"{Labels.Current.Get(lang, "fact.diskPowerOnHours")}: {h:N0}");
            Disks.Add(new DiskRow(Labels.Current.Value(lang, Optimizer.Core.Findings.FactValues.Disk(d.Name, d.MediaType, d.BusType)), Labels.Current.Get(lang, $"value.health{d.Health}"),
                d.IsCritical ? "Critical" : d.IsProblem ? "Problem" : d.Health == Optimizer.Core.Hardware.DiskHealthStatus.Unknown ? "Unknown" : "Ok",
                details.Count > 0 ? string.Join(", ", details) : Loc.Instance[elevated ? "Health_NoCounters" : "Health_CountersNeedAdmin"]));
        }
    }
}
