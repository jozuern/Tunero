using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

// ---------------- Tools, tab Power and sleep ----------------

public sealed record PowerOption(uint Value, string Text)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Text;
}

/// <summary>One setting on mains or on battery: what is set now, what else there is, and whether this app can undo it.</summary>
public sealed partial class PowerSide : ObservableObject
{
    private readonly Action<PowerSide, PowerOption> _choose;
    private PowerOption _selected;

    public PowerSide(PowerChoice choice, string lang, string title, bool named, bool canUndo, Action<PowerSide, PowerOption> choose)
    {
        Choice = choice;
        _choose = choose;
        Options = choice.Options.Select(v => new PowerOption(v, Text(choice, v, lang))).ToList();
        _selected = Options.First(o => o.Value == choice.Now);
        Label = named ? Loc.Instance[choice.Battery ? "PowerSleep_Battery" : "PowerSleep_Mains"] : null;
        Name = Label is null ? title : $"{title}, {Label}";
        CanUndo = canUndo;
    }

    public PowerChoice Choice { get; }
    public IReadOnlyList<PowerOption> Options { get; }

    /// <summary>"Plugged in", "On battery"; null on a PC without a battery, where there is one side only.</summary>
    public string? Label { get; }

    /// <summary>What a screen reader says for the box, and for its button to undo.</summary>
    public string Name { get; }

    public string UndoName => Loc.Instance.Format("Changes_UndoName", Name);

    /// <summary>This app changed it and has the value from before.</summary>
    public bool CanUndo { get; }

    /// <summary>Bound to the box: another entry is applied after its confirmation.</summary>
    public PowerOption Selected
    {
        get => _selected;
        set
        {
            // A box whose list goes away writes null.
            if (value is null || ReferenceEquals(value, _selected)) return;
            _selected = value;
            OnPropertyChanged();
            if (value.Value != Choice.Now) _choose(this, value);
        }
    }

    /// <summary>After a cancelled confirmation the box shows again what is set.</summary>
    public void Reset()
    {
        _selected = Options.First(o => o.Value == Choice.Now);
        OnPropertyChanged(nameof(Selected));
    }

    /// <summary>"After 10 minutes", "Never", "Sleep": the words of the confirmation and the Changes page, as an entry of a list.</summary>
    private static string Text(PowerChoice choice, uint value, string lang) => TextOf(choice.IsTime, value, lang);

    internal static string TextOf(bool isTime, uint value, string lang)
    {
        var text = Labels.Current.Display(lang, FormattableString.Invariant($"{(isTime ? "@after" : "@button")}:{value};{value}"));
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}

/// <summary>A card of the tab: the setting with its mains side and, on a laptop, its battery side.</summary>
public sealed record PowerRow(PowerChoiceKind Kind, string Title, string Hint, Wpf.Ui.Controls.SymbolRegular Icon, IReadOnlyList<PowerSide> Sides)
{
    public string DetailsName => Loc.Instance.Format("Common_DetailsName", Title);

    public override string ToString() => Title;
}

/// <summary>
/// When the screen turns off and the PC goes to sleep, and what the power button and the lid do (Tools, tab Power and
/// sleep): the values of the active power plan, each applied, backed up and undone like a tweak (<see cref="PowerChoices"/>).
/// </summary>
public sealed partial class PowerSleepViewModel(IPageHost owner, AppServices services) : PageViewModel(owner)
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Tools];

    /// <summary>A desktop has no battery side and no lid: the scan knows which one it is.</summary>
    protected override bool UsesProfile => true;

    /// <summary>Its own changes undone elsewhere, and a change of the plan, whose values these are.</summary>
    protected override bool AffectedBy(TweakDefinition? change) => change is null or { Category: PowerChoices.Category or "Power" };

    public ObservableCollection<PowerRow> Rows { get; } = [];

    /// <summary>"These belong to the power plan Balanced": another plan has its own values.</summary>
    [ObservableProperty] private string? _planText;

    /// <summary>Nothing could be read (a PC that hides the settings, an error of the power service).</summary>
    [ObservableProperty] private bool _nothingFound;

    private IReadOnlyList<PowerChoice> _read = [];
    private HashSet<string> _changed = [];
    private string? _plan, _builtInPlan;

    protected override async Task LoadAsync()
    {
        var laptop = Owner.Profile?.IsLaptop == true;
        var (choices, changed, plan) = await Task.Run(() =>
        {
            var power = services.Context.Power;
            var read = PowerChoices.Read(power, laptop);
            var active = power.ActiveScheme();
            // A built-in plan by its name in the app's language: Windows keeps it in its own.
            _builtInPlan = Optimizer.Core.Actions.PowerAliases.BuiltInName(active);
            return (read, read.Select(c => PowerChoices.IdFor(c.Kind, c.Battery)).Where(services.Store.Exists).ToHashSet(StringComparer.Ordinal),
                power.Schemes().FirstOrDefault(s => s.Id == active).Name);
        });
        (_read, _changed, _plan) = (choices, changed, plan);
        Build();
    }

    protected override Task RelabelAsync()
    {
        Build();
        return Task.CompletedTask;
    }

    private void Build()
    {
        Rows.Clear();
        foreach (var kind in _read.GroupBy(c => c.Kind))
        {
            var title = Loc.Instance[$"PowerSleep_{kind.Key}"];
            var sides = kind.OrderBy(c => c.Battery)
                .Select(c => new PowerSide(c, Lang, title, named: _read.Any(o => o.Battery), _changed.Contains(PowerChoices.IdFor(c.Kind, c.Battery)),
                    (side, option) => ChooseAsync(side, option).Forget("power setting"))).ToList();
            Rows.Add(new PowerRow(kind.Key, title, Loc.Instance[$"PowerSleep_{kind.Key}Hint"], Icon(kind.Key), sides));
        }
        NothingFound = Rows.Count == 0;
        var plan = _builtInPlan is { } known ? Labels.Current.Get(Lang, $"value.plan.{known}") : _plan;
        PlanText = Rows.Count == 0 || string.IsNullOrEmpty(plan) ? null : Loc.Instance.Format("PowerSleep_Plan", plan);
    }

    private static Wpf.Ui.Controls.SymbolRegular Icon(PowerChoiceKind kind) => kind switch
    {
        PowerChoiceKind.ScreenOff => Wpf.Ui.Controls.SymbolRegular.Desktop24,
        PowerChoiceKind.Sleep => Wpf.Ui.Controls.SymbolRegular.WeatherMoon24,
        PowerChoiceKind.PowerButton => Wpf.Ui.Controls.SymbolRegular.Power24,
        _ => Wpf.Ui.Controls.SymbolRegular.Laptop24,
    };

    private async Task ChooseAsync(PowerSide side, PowerOption option)
    {
        // Not inside the box's selection change: the confirmation opens from here.
        await Task.Yield();
        try
        {
            await Owner.Runner.InTurnAsync(async () =>
            {
                if (!ChangeGate.Instance.CanChange)
                {
                    Owner.ShowResult(Loc.Instance["Change_Busy"]);
                    return;
                }
                var (kind, battery) = (side.Choice.Kind, side.Choice.Battery);
                var change = PowerChoices.Tweak(kind, battery, option.Value);
                // The value from before the first change: that is Undo, so nothing stays listed on the Changes page.
                var isOriginal = await Task.Run(() => PowerChoices.Original(services.Store.Get(change.Id), services.Context.Power, battery) == option.Value);
                if (isOriginal) await Owner.Runner.UndoAsync(change);
                else await Owner.Runner.ApplyAsync(change);
            });
        }
        finally
        {
            // After a change the page reads again and builds new rows; a cancelled one leaves this row.
            side.Reset();
        }
    }

    [RelayCommand]
    private Task UndoAsync(PowerSide? side) => side is null ? Task.CompletedTask : Owner.Runner.InTurnAsync(async () =>
    {
        if (ChangeGate.Instance.CanChange) await Owner.Runner.UndoAsync(PowerChoices.Tweak(side.Choice.Kind, side.Choice.Battery, side.Choice.Now));
        else Owner.ShowResult(Loc.Instance["Change_Busy"]);
    });

    /// <summary>The explanation page (one for all of them) with the value of this setting in the details pane.</summary>
    [RelayCommand]
    private async Task ShowDetailsAsync(PowerRow? row)
    {
        if (row?.Sides is not [var side, ..]) return;
        var tweak = PowerChoices.Tweak(side.Choice.Kind, side.Choice.Battery, side.Choice.Now);
        var facts = Owner.Facts;
        var status = await Task.Run(() => services.Engine.Detect(tweak, facts));
        Owner.SelectedItem = new TweakItemViewModel(status, Lang, services.Engine, Owner);
    }
}
