using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Optimizer.App.Services;
using Optimizer.Core.Measure;
using Optimizer.Core.Startup;

namespace Optimizer.App.ViewModels;

/// <summary>One start of Windows in the chart of the Startup page.</summary>
/// <param name="Seconds">How long it took.</param>
/// <param name="Since">After the last entry was turned off: these bars have the accent color, the ones before are grey.</param>
/// <param name="Text">"41 seconds, 21.12.2026 08:12", the tooltip.</param>
public sealed record BootBar(double Seconds, bool Since, string Text);

/// <summary>
/// The card "How long Windows takes to start" on the Startup page (<see cref="BootTimes"/>): the last start in its header,
/// the last ones as bars, and what the starts before and since a change say. Where Windows recorded nothing or the log
/// cannot be read, one line says that instead of a card.
/// </summary>
public sealed partial class BootTimesViewModel : ObservableObject
{
    /// <summary>The bars of the chart: as many as can be told apart in the narrowest window.</summary>
    internal const int Shown = 12;

    /// <summary>The last start, in the card's header; null without one.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasStarts), nameof(SpokenName))] private string? _lastText;

    /// <summary>Why there is no card: not readable or nothing recorded.</summary>
    [ObservableProperty] private string? _missingText;

    [ObservableProperty] private IReadOnlyList<BootBar> _bars = [];

    /// <summary>The starts before and since the changes, in a sentence, or what is missing for a comparison.</summary>
    [ObservableProperty] private string _comparisonText = "";

    /// <summary>What the chart shows, in words for screen readers.</summary>
    [ObservableProperty] private string _chartText = "";

    /// <summary>The bars have two colors: the line under the chart names them.</summary>
    [ObservableProperty] private bool _hasBothSides;

    /// <summary>The two parts of the last start, for the full view; null when Windows did not record them.</summary>
    [ObservableProperty] private string? _partsText;

    public bool HasStarts => LastText is not null;

    /// <summary>What a screen reader says for the folded card.</summary>
    public string SpokenName => $"{Loc.Instance["Boot_Title"]}. {LastText}";

    /// <param name="turnedOff">When each entry was turned off or deleted here.</param>
    public void Show(BootTimes times, IReadOnlyList<DateTimeOffset> turnedOff)
    {
        if (times.State != BootTimesState.Found)
        {
            LastText = PartsText = null;
            Bars = [];
            MissingText = Loc.Instance[times.State == BootTimesState.NotReadable ? "Boot_NotReadable" : "Boot_None"];
            return;
        }
        MissingText = null;
        var comparison = times.Since(turnedOff);
        var bars = times.Starts.TakeLast(Shown)
            .Select(s => new BootBar(s.Took.TotalSeconds, comparison is null || s.At > comparison.Last.UtcDateTime, Loc.Instance.Format("Boot_Start", Seconds(s.Took.TotalSeconds), Date(s.At))))
            .ToList();
        Bars = bars;
        HasBothSides = bars.Any(b => b.Since) && bars.Any(b => !b.Since);
        ChartText = Loc.Instance.Format(bars.Count == 1 ? "Boot_ChartSpokenOne" : "Boot_ChartSpoken", bars.Count, string.Join("; ", bars.Select(b => b.Text)));
        ComparisonText = Compare(comparison);
        LastText = Loc.Instance.Format("Boot_Last", bars[^1].Text);
        PartsText = times.Starts[^1].Parts is var (main, after) ? Loc.Instance.Format("Boot_Parts", Seconds(main.TotalSeconds), Seconds(after.TotalSeconds)) : null;
    }

    /// <summary>The recorded starts before and since the changes. Never that the change is the reason: more differs between two starts.</summary>
    internal static string Compare(BootComparison? c)
    {
        if (c is null) return Loc.Instance["Boot_NoChange"];
        var t = c.Times;
        if (t.Result == Comparison.NotEnoughRuns) return Loc.Instance.Format("Boot_TooFew", Day(c.Last), t.AfterRuns, t.BeforeRuns, RunComparer.MinRuns);
        return Loc.Instance.Format(t.Result switch
        {
            Comparison.Better => "Boot_Shorter",
            Comparison.Worse => "Boot_Longer",
            _ => "Boot_NoDifference",
        }, Seconds(t.AfterMean), Seconds(t.BeforeMean), t.AfterRuns, t.BeforeRuns, Day(c.Last));
    }

    private static string Seconds(double seconds) => Math.Round(seconds).ToString(CultureInfo.CurrentCulture);

    private static string Date(DateTime utc) => DateText.DateAndClock(utc.ToLocalTime());

    private static string Day(DateTimeOffset at) => DateText.Date(at.LocalDateTime);
}
