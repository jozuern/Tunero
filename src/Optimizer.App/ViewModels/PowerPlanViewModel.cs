using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Power;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// Windows tweaks, Power plan: every setting of the active plan by group, with what is set, what Windows ships and who changed
/// it (<see cref="PowerSettings"/>). A value is chosen in the details pane and applied, backed up and undone like a tweak.
/// </summary>
public sealed partial class PowerPlanViewModel : PageViewModel
{
    /// <summary>The filters, and the columns that sort (<see cref="Sort"/>).</summary>
    public const string All = "all", Mine = "mine", Differs = "differs", ByName = "name", ByChanged = "changed";

    private PowerPlan? _plan;

    /// <summary>The language of the texts in <see cref="_plan"/>: they come from Windows, not from the app's own strings.</summary>
    private string? _language;

    private IReadOnlyList<PowerSettingRow> _rows = [];
    private Dictionary<Guid, PowerGroupRow> _groups = [];

    /// <summary>The groups somebody closed; they stay closed when the plan is read again.</summary>
    private readonly HashSet<Guid> _closed = [];

    public PowerPlanViewModel(IPageHost owner) : base(owner)
    {
        Filters = new ChipRow([All, Mine, Differs], Fill);
        Sort.Changed += (_, _) => Fill();
    }

    protected override IReadOnlyList<Page> ShownOn => [Page.PowerPlan];

    /// <summary>Only a PC with a battery has a second value for each setting, and the scan knows which one it is.</summary>
    protected override bool UsesProfile => true;

    /// <summary>Every change of a power setting, by this page, by Power and sleep or by a tweak, and another plan.</summary>
    protected override bool AffectedBy(TweakDefinition? change) => change is null || change.Actions.Any(a => a is PowerSettingAction or PowerSchemeAction);

    internal Action<string> Say { get; init; } = Announcer.Say;

    /// <summary>Shows the change that set a value, by its id.</summary>
    internal Action<string> OpenChange { get; init; } = _ => { };

    /// <summary>Goes to where a plan is chosen.</summary>
    internal Action OpenPlans { get; init; } = () => { };

    /// <summary>Reading works for everybody, writing a plan is for administrators.</summary>
    public bool IsElevated => Owner.Services.Elevation.IsElevated;

    /// <summary>The groups with their settings, or the settings alone while a column sorts.</summary>
    public ObservableCollection<ITableRow> Rows { get; } = [];

    public ChipRow Filters { get; }
    public TableSort Sort { get; } = new();

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _showHidden;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MainsHead))]
    private bool _hasBattery;

    /// <summary>"Active plan: Balanced"; empty until it is read.</summary>
    [ObservableProperty] private string _planText = "";

    /// <summary>Whether Tunero made the plan, and where its defaults come from when that is not the plan itself.</summary>
    [ObservableProperty] private string _planNote = "";

    /// <summary>The plan could not be read.</summary>
    [ObservableProperty] private bool _nothingFound;

    [ObservableProperty] private bool _noMatch;

    /// <summary>"Show hidden matches (3)": what the search or a filter finds among the hidden settings; null for nothing.</summary>
    [ObservableProperty] private string? _hiddenMatches;

    public string MainsHead => Loc.Instance[HasBattery ? "PowerSleep_Mains" : "PowerPlan_ColValue"];

    partial void OnSearchChanged(string value)
    {
        // A match in a closed group would stay unseen.
        if (value.Trim().Length > 0) OpenAllGroups();
        Fill();
    }

    partial void OnShowHiddenChanged(bool value) => Fill();

    // ---- reading ----

    protected override Task LoadAsync() => ReadAsync(everything: false);

    /// <summary>The names come from Windows: in another language they are read again.</summary>
    protected override Task RelabelAsync() => ReadAsync(everything: true);

    /// <summary>F5: also the settings themselves, which a driver can add.</summary>
    [RelayCommand]
    private Task RefreshAsync()
    {
        _plan = null;
        return ReloadAsync();
    }

    /// <param name="everything">The settings with their texts, about half a second; otherwise only the values, where it is still the same plan.</param>
    private async Task ReadAsync(bool everything)
    {
        var (services, lang, before) = (Owner.Services, Lang, _plan);
        // The filters stand there while the first reading goes on, and need their names for that.
        if (before is null) Fill();
        var battery = Owner.Profile?.System?.HasBattery == true;
        var (plan, sameSettings, by) = await Task.Run(() =>
        {
            var power = services.Context.Power;
            if (services.Context.PowerSettings is not { } reader) return (null, false, new Dictionary<(Guid, Guid, bool), string>());
            var values = everything || before is null || _language != lang ? null : PowerSettings.WithValues(before, power, reader);
            var read = values ?? PowerSettings.Read(power, reader, services.Catalog, lang);
            return (read, values is not null, read is null ? new Dictionary<(Guid, Guid, bool), string>() : PowerSettings.ChangedBy(read, Backups(services.Store)));
        });
        (_plan, _language) = (plan, lang);
        HasBattery = battery;
        OnPropertyChanged(nameof(MainsHead));
        NothingFound = plan is null;
        if (sameSettings) UpdateRows(plan!, by);
        else BuildRows(plan, by);
        ShowPlan();
        Fill();
    }

    private static IReadOnlyList<TweakBackup> Backups(BackupStore store)
    {
        try
        {
            return store.All();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("power", $"backups unreadable, so no change is named: {ex.Message}");
            return [];
        }
    }

    /// <summary>The same rows with their new values: the list, its place and the open details stay.</summary>
    private void UpdateRows(PowerPlan plan, IReadOnlyDictionary<(Guid, Guid, bool), string> by)
    {
        foreach (var (row, setting) in _rows.Zip(plan.Settings)) row.Show(setting, HasBattery, Changes(setting, by));
    }

    private void BuildRows(PowerPlan? plan, IReadOnlyDictionary<(Guid, Guid, bool), string> by)
    {
        var open = (Owner.SelectedItem as PowerSettingRow)?.Key;
        _groups = plan?.Groups.ToDictionary(g => g.Id, g => new PowerGroupRow(g) { IsExpanded = !_closed.Contains(g.Id) }) ?? [];
        _rows = plan is null ? [] : [.. plan.Groups.SelectMany(g => g.Settings.Select(s => new PowerSettingRow(this, g, s, Lang, HasBattery, Changes(s, by))))];
        if (open is not null) Owner.SelectedItem = RowOf(open);
    }

    private SettingChanges Changes(PowerSetting setting, IReadOnlyDictionary<(Guid, Guid, bool), string> by)
    {
        SettingChange? Of(bool battery) =>
            !by.TryGetValue((setting.Info.Group, setting.Info.Id, battery), out var id) ? null
            : PowerSettings.IsOwn(id) ? new SettingChange(id, "Tunero", IsOwn: true)
            : new SettingChange(id, PageHosts.ChangeTitle(Owner, id) ?? id, IsOwn: false);
        return new SettingChanges(Of(false), HasBattery ? Of(true) : null);
    }

    private void ShowPlan()
    {
        if (_plan is not { } plan)
        {
            (PlanText, PlanNote) = ("", "");
            return;
        }
        // A plan of Windows by its name in the app's language: Windows keeps it in its own.
        string? BuiltIn(Guid id) => PowerAliases.BuiltInName(id) is { } known ? Labels.Current.Get(Lang, $"value.plan.{known}") : null;
        PlanText = Loc.Instance.Format("PowerPlan_Active", BuiltIn(plan.Id) ?? plan.Name);
        PlanNote = string.Join(" ", new[]
        {
            plan.MadeBy is null ? null : Loc.Instance["PowerPlan_MadeBy"],
            plan.Type is not { } type ? Loc.Instance["PowerPlan_NoDefaults"]
                : type != plan.Id && BuiltIn(type) is { } from ? Loc.Instance.Format("PowerPlan_DefaultsFrom", from) : null,
        }.OfType<string>());
    }

    // ---- the list ----

    /// <summary>The list has the headings of its groups: not while a column sorts it.</summary>
    [ObservableProperty] private bool _isGrouped = true;

    /// <summary>What the search, the filters and the order leave, with the numbers of the filters.</summary>
    private void Fill()
    {
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        static bool Passes(PowerSettingRow row, string filter) => filter switch { Mine => row.IsMine, Differs => row.Differs, _ => true };
        var found = _rows.Where(r => r.Matches(words)).ToList();
        var seen = ShowHidden ? found : found.Where(r => !r.IsHidden).ToList();
        foreach (var (key, name) in new[] { (All, "PowerPlan_All"), (Mine, "PowerPlan_Mine"), (Differs, "PowerPlan_Differs") })
            Filters.Show(key, Loc.Instance[name], _plan is null ? null : seen.Count(r => Passes(r, key)));
        var shown = seen.Where(r => Passes(r, Filters.Key)).ToList();
        var hidden = ShowHidden || (words.Length == 0 && Filters.Key == All) ? 0 : found.Count(r => r.IsHidden && Passes(r, Filters.Key));
        HiddenMatches = hidden > 0 ? Loc.Instance.Format("PowerPlan_HiddenMatches", hidden) : null;
        NoMatch = _rows.Count > 0 && shown.Count == 0;

        var grouped = IsGrouped = Sort.Key is null;
        foreach (var row in _rows) row.ShownGroup = grouped ? "" : row.Group;
        var rows = new List<ITableRow>();
        if (grouped)
            foreach (var group in shown.GroupBy(r => r.Setting.Info.Group))
            {
                var heading = _groups[group.Key];
                heading.Count = group.Count();
                rows.Add(heading);
                if (heading.IsExpanded) rows.AddRange(group);
            }
        else rows.AddRange(Sort.Order(shown, (r, key) => key == ByName ? r.Title : r.ByText.Length > 0 ? r.ByText : null));
        ActivityList.Sync(Rows, rows);
    }

    [RelayCommand]
    private void ToggleGroup(PowerGroupRow group)
    {
        group.IsExpanded = !group.IsExpanded;
        if (group.IsExpanded) _closed.Remove(group.Id);
        else _closed.Add(group.Id);
        Fill();
        // The focus stays on the heading, so a screen reader would say nothing.
        Say(group.RowHelp);
    }

    private void OpenAllGroups()
    {
        _closed.Clear();
        foreach (var group in _groups.Values) group.IsExpanded = true;
    }

    [RelayCommand]
    private void ShowHiddenMatches() => ShowHidden = true;

    [RelayCommand]
    private void Open(PowerSettingRow row) => Owner.SelectedItem = row;

    [RelayCommand]
    private void ChoosePlan() => OpenPlans();

    /// <summary>The row with this key, for the details pane; null when the plan has no such setting.</summary>
    internal PowerSettingRow? RowOf(string key) => _rows.FirstOrDefault(r => r.Key == key);

    /// <summary>Developer aid (--power-setting): the details of the first setting whose name has this text.</summary>
    internal void ShowSetting(string text)
    {
        ShowHidden = true;
        if (_rows.FirstOrDefault(r => r.Title.Contains(text, StringComparison.OrdinalIgnoreCase)) is { } row) Open(row);
    }

    // ---- changing ----

    [RelayCommand]
    private Task ApplyAsync(PowerSideEditor? side) => side is { CanApply: true, Chosen: { } value } ? WriteAsync(side, value) : Task.CompletedTask;

    [RelayCommand]
    private Task SetDefaultAsync(PowerSideEditor? side) => side is { CanSetDefault: true, Default: { } value } ? WriteAsync(side, value) : Task.CompletedTask;

    [RelayCommand]
    private Task UndoAsync(PowerSideEditor? side) => side is not { CanUndo: true } ? Task.CompletedTask : InTurnAsync(async () =>
    {
        // The change as it was stored: the value set now can be one Windows does not list, which no change can be made of.
        if (Owner.Services.Engine.Resolve(PowerSettings.IdFor(side.Setting.Info, side.Battery)) is { } change) await Owner.Runner.UndoAsync(change);
    });

    [RelayCommand]
    private void ShowOther(PowerSideEditor? side)
    {
        if (side?.Other is { } other) OpenChange(other.Id);
    }

    private Task WriteAsync(PowerSideEditor side, uint value) => InTurnAsync(async () =>
    {
        if (PowerSettings.Tweak(side.Setting, side.Battery, value) is not { } change) return;
        var services = Owner.Services;
        var (samePlan, isOriginal) = await Task.Run(() => (services.Context.Power.ActiveScheme() == _plan?.Id, Original(services, change.Id, side.Battery) == value));
        if (!samePlan)
        {
            // The change would go to the plan that is active now, whose values nobody has seen yet.
            await ReloadAsync();
            Owner.ShowResult(Loc.Instance["PowerPlan_OtherPlan"], InfoBarSeverity.Warning);
        }
        // The value from before the first change: that is Undo, so nothing stays listed on the Changes page.
        else if (isOriginal) await Owner.Runner.UndoAsync(change);
        else await Owner.Runner.ApplyAsync(change);
    });

    private static uint? Original(AppServices services, string id, bool battery)
    {
        try
        {
            return PowerChoices.Original(services.Store.Get(id), services.Context.Power, battery);
        }
        catch (BackupUnreadableException)
        {
            return null;   // the change itself says that its backup cannot be read
        }
    }

    private Task InTurnAsync(Func<Task> change) => Owner.Runner.InTurnAsync(async () =>
    {
        if (ChangeGate.Instance.CanChange) await change();
        else Owner.ShowResult(Loc.Instance["Change_Busy"]);
    });
}

/// <summary>A change that wrote one side of a setting: its id, and whose it is.</summary>
/// <param name="IsOwn">Made on this page or on Power and sleep, so it is undone here.</param>
public sealed record SettingChange(string Id, string Title, bool IsOwn);

/// <summary>Who changed the two sides; null: nobody, or no battery.</summary>
public sealed record SettingChanges(SettingChange? Mains, SettingChange? Battery)
{
    public SettingChange? Of(bool battery) => battery ? Battery : Mains;
}

/// <summary>The heading of a group of settings.</summary>
public sealed partial class PowerGroupRow(PowerGroup group) : ObservableObject, IGroupRow
{
    public Guid Id => group.Id;
    public string Name => group.Name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RowHelp))]
    private bool _isExpanded;

    /// <summary>How many of its settings the list shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RowHelp))]
    private int _count;

    public string RowName => Name;
    public string RowHelp => Loc.Instance.Format(IsExpanded ? "PowerPlan_GroupOpen" : "PowerPlan_GroupClosed", Count);

    /// <summary>As the other tables' rows: the template binds it.</summary>
    public bool IsPicked => false;

    public override string ToString() => Name;
}

/// <summary>A setting in the list and, opened, in the details pane. It lives as long as its plan and takes new values in place.</summary>
public sealed class PowerSettingRow : InspectorItem, ITableRow
{
    private readonly PowerPlanViewModel _page;
    private readonly string _searched;
    private IReadOnlyList<PowerSideEditor>? _sides;
    private string _shownGroup = "";

    internal PowerSettingRow(PowerPlanViewModel page, PowerGroup group, PowerSetting setting, string lang, bool battery, SettingChanges changes)
    {
        _page = page;
        (Setting, HasBattery, Changes) = (setting, battery, changes);
        Group = group.Name;
        Title = setting.Info.Name;
        Summary = setting.Info.Description;
        Status = "Info";
        if (setting.Info.Hidden) Badges = [new Badge(Loc.Instance["PowerPlan_HiddenBadge"], false, Loc.Instance["PowerPlan_HiddenBadgeTip"])];
        _searched = string.Join('\n', setting.Info.Name, group.Name, setting.Info.Description, setting.Info.Id);
        MarkdownFactory = () => Document(setting.Info, lang);
    }

    public PowerSetting Setting { get; private set; }
    public bool HasBattery { get; private set; }
    internal SettingChanges Changes { get; private set; }

    public override string Key => $"powerSetting:{Setting.Info.Group:N}:{Setting.Info.Id:N}";

    public string Group { get; }
    public bool IsHidden => Setting.Info.Hidden;

    public string MainsText => Text(Setting.Mains.Now);
    public string BatteryText => HasBattery ? Text(Setting.Battery.Now) : "";

    /// <summary>What Windows ships, "a / b" where the battery has another value; empty when Windows does not say.</summary>
    public string DefaultText => (Setting.Mains.Default, HasBattery ? Setting.Battery.Default : null) switch
    {
        (null, null) => "",
        ({ } mains, null) => Text(mains),
        ({ } mains, { } battery) when mains == battery => Text(mains),
        var (mains, battery) => $"{Text(mains)} / {Text(battery)}",
    };

    /// <summary>Who changed it: Tunero on this page, a tweak by its name, or a policy; empty for nobody.</summary>
    public string ByText => string.Join(", ", new[] { Changes.Mains?.Title, Changes.Battery?.Title, ByPolicy ? Loc.Instance["PowerPlan_ByPolicy"] : null }.OfType<string>().Distinct());

    private bool ByPolicy => Setting.Mains.ByPolicy || (HasBattery && Setting.Battery.ByPolicy);

    public bool IsMine => Changes.Mains is not null || Changes.Battery is not null;
    public bool Differs => Setting.Mains.DiffersFromDefault || (HasBattery && Setting.Battery.DiffersFromDefault);

    /// <summary>The group behind the name while the list has no headings.</summary>
    public string ShownGroup
    {
        get => _shownGroup;
        internal set => SetProperty(ref _shownGroup, value);
    }

    public string RowName => Title;

    public string? RowHelp => Sentences(ShownGroup, NowText,
        DefaultText.Length > 0 ? Loc.Instance.Format("PowerPlan_ColumnIs", Loc.Instance["PowerPlan_ColDefault"], DefaultText) : null,
        ByText.Length > 0 ? Loc.Instance.Format("PowerPlan_ChangedBy", ByText) : null,
        IsHidden ? Loc.Instance["PowerPlan_HiddenBadgeTip"] : null);

    /// <summary>As the other tables' rows: the template binds it.</summary>
    public bool IsPicked => false;

    private string NowText => HasBattery ? Loc.Instance.Format("PowerPlan_NowBoth", MainsText, BatteryText) : Loc.Instance.Format("PowerPlan_Now", MainsText);

    /// <summary>The values stand in their boxes right under it: the line over them says how they compare with Windows'.</summary>
    public override string StatusText => Loc.Instance[Differs ? "PowerPlan_Differs"
        : Setting.Mains.Now is null || (HasBattery && Setting.Battery.Now is null) ? "PowerPlan_Unknown"
        : Setting.Mains.Default is null || (HasBattery && Setting.Battery.Default is null) ? "PowerPlan_DefaultUnknown" : "PowerPlan_ColDefault"];

    /// <summary>The controls for the values, built for the row that is open.</summary>
    public IReadOnlyList<PowerSideEditor> Sides => _sides ??= [.. (HasBattery ? new[] { false, true } : [false]).Select(battery => new PowerSideEditor(_page, this, battery))];

    public override object Editor => this;

    internal bool Matches(string[] words) => words.All(w => _searched.Contains(w, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>The values as they are now; what is typed for a side whose value stayed is kept.</summary>
    internal void Show(PowerSetting setting, bool battery, SettingChanges changes)
    {
        if (battery != HasBattery) _sides = null;
        else if ((setting.Mains, setting.Battery, changes) == (Setting.Mains, Setting.Battery, Changes)) return;
        (Setting, HasBattery, Changes) = (setting, battery, changes);
        foreach (var side in _sides ?? []) side.Read();
        OnPropertyChanged("");
    }

    /// <summary>As Windows names the value; the times of Windows Settings in the words used there: "After 15 minutes" and "Never", not "900 Seconds" and "0 Seconds".</summary>
    internal static string TextOf(PowerSettingInfo info, uint value) =>
        PowerAliases.IsTimeout(info.Id) ? PowerSide.TextOf(isTime: true, value, Loc.Instance.Language) : info.Text(value);

    private string Text(uint? value) => value is { } v ? TextOf(Setting.Info, v) : Loc.Instance["PowerPlan_Unknown"];

    /// <summary>What Windows says about the setting and what it takes, then the page about changing one; no value of now, which would grow old.</summary>
    private static string Document(PowerSettingInfo info, string lang)
    {
        var loc = Loc.Instance;
        var text = new System.Text.StringBuilder();
        void Line(string line) => text.AppendLine(line).AppendLine();
        Line($"# {info.Name}");
        Line(info.Description.Length > 0 ? info.Description : loc["PowerPlan_DocNoText"]);
        if (info.Range is not null || info.Options.Count > 0)
        {
            Line($"## {loc["PowerPlan_DocValues"]}");
            if (info.Range is { } range) Line(PowerSideEditor.RangeOf(range));
            foreach (var option in info.Options)
                text.AppendLine(option.Description.Length > 0 && option.Description != option.Name ? $"- **{info.Text(option.Index)}**: {option.Description}" : $"- **{info.Text(option.Index)}**");
            text.AppendLine();
        }
        if (DocStore.GetOrEnglish(PowerSettings.DocId, lang) is { } page)
            foreach (var section in page.Sections.Where(s => s.Heading != DocHeadings.Summary(page.Language)))
            {
                Line($"## {section.Heading}");
                Line(section.Body.Trim());
            }
        Line($"## {loc["PowerPlan_DocIds"]}");
        text.AppendLine($"- {loc["PowerPlan_DocGroup"]}: `{info.Group}`");
        text.AppendLine($"- {loc["PowerPlan_ColName"]}: `{info.Id}`");
        return text.ToString();
    }
}

/// <summary>
/// One side of a setting in the details pane, mains or battery: what is chosen, whether Windows takes it, and what can be done.
/// A value is only written with Apply, so a list can be looked through and a number typed without a change for each step.
/// </summary>
public sealed class PowerSideEditor : ObservableObject
{
    private readonly PowerPlanViewModel _page;
    private readonly PowerSettingRow _row;
    private uint? _now;
    private PowerOption? _selected;
    private string _text = "";

    internal PowerSideEditor(PowerPlanViewModel page, PowerSettingRow row, bool battery)
    {
        (_page, _row, Battery) = (page, row, battery);
        Label = row.HasBattery ? Loc.Instance[battery ? "PowerSleep_Battery" : "PowerSleep_Mains"] : null;
        Name = Label is null ? row.Title : $"{row.Title}, {Label}";
        var info = row.Setting.Info;
        var options = info.Options.Select(o => new PowerOption(o.Index, info.Text(o.Index))).ToList();
        // A value Windows does not list still shows as what is set.
        if (Now is { } now && options.Count > 0 && !info.Accepts(now)) options.Insert(0, new PowerOption(now, info.Text(now)));
        Options = options;
        Take();
    }

    public PowerSetting Setting => _row.Setting;
    public bool Battery { get; }

    /// <summary>"Plugged in", "On battery"; null on a PC without a battery, where there is one side only.</summary>
    public string? Label { get; }

    /// <summary>The setting and its side, for screen readers.</summary>
    public string Name { get; }

    public string ApplyName => $"{Loc.Instance["Confirm_Apply"]}: {Name}";
    public string UndoName => Loc.Instance.Format("Changes_UndoName", Name);
    public string DefaultName => $"{Loc.Instance["Default_SetBack"]}: {Name}";

    /// <summary>The page, for the commands: a template of the details pane has no other way to it.</summary>
    public PowerPlanViewModel Page => _page;

    internal uint? Now => Setting.Side(Battery).Now;
    internal uint? Default => Setting.Side(Battery).Default;

    /// <summary>The change of a tweak or a fix that holds the value; null for nobody or for this page's own.</summary>
    internal SettingChange? Other => _row.Changes.Of(Battery) is { IsOwn: false } other ? other : null;

    public bool HasOther => Other is not null && Setting.Locked(Battery) is null;

    /// <summary>Why the value cannot be changed here; null where it can.</summary>
    public string? ReadOnlyText => Setting.Locked(Battery) switch
    {
        PowerRefusal.NotRead => Loc.Instance["PowerPlan_NotRead"],
        PowerRefusal.ByPolicy => Labels.Current.Get(Loc.Instance.Language, TweakEngine.PolicyBlock),
        PowerRefusal.ValuesUnknown => Loc.Instance["PowerPlan_ValuesUnknown"],
        _ => Other is { } other ? Loc.Instance.Format("PowerPlan_SetByOther", other.Title) : null,
    };

    public bool IsEditable => ReadOnlyText is null;
    public bool IsNumber => IsEditable && Setting.Info.Range is not null;
    public bool IsChoice => IsEditable && Setting.Info.Range is null;

    public IReadOnlyList<PowerOption> Options { get; }

    /// <summary>Bound to the box with the choices.</summary>
    public PowerOption? Selected
    {
        get => _selected;
        set
        {
            // A box whose list goes away writes null.
            if (value is null || value == _selected) return;
            _selected = value;
            OnPropertyChanged("");
        }
    }

    /// <summary>Bound to the box for a number.</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (value == _text) return;
            _text = value;
            OnPropertyChanged("");
        }
    }

    public string Unit => Setting.Info.Range?.Unit ?? "";
    public string RangeText => Setting.Info.Range is { } range ? RangeOf(range) : "";

    /// <summary>The value that Apply writes; null while the box holds none.</summary>
    internal uint? Chosen => Setting.Info.Range is null ? _selected?.Value
        : uint.TryParse(_text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>What is wrong with the number; an empty box is only not filled in yet.</summary>
    public string? Error => !IsNumber || _text.Trim().Length == 0 || Setting.Info.Range is not { } range || (Chosen is { } value && range.Holds(value)) ? null
        : range.Step > 1 ? Loc.Instance.Format("PowerPlan_NotInSteps", Plain(range.Min), Plain(range.Max), Plain(range.Step))
        : Loc.Instance.Format("PowerPlan_NotInRange", Plain(range.Min), Plain(range.Max));

    public bool ShowsRange => IsNumber && Error is null;

    /// <summary>What a screen reader adds to the box: what it takes, or what is wrong.</summary>
    public string BoxHelp => Error ?? RangeText;

    /// <summary>What the chosen value brings that people do not expect.</summary>
    public string? Caution => IsEditable && Chosen is { } value && Setting.Cautions.FirstOrDefault(c => c.Value == value) is { } caution
        ? Labels.Current.Get(Loc.Instance.Language, caution.TextKey) : null;

    public bool HasCaution => Caution is not null;

    public bool CanApply => _page.IsElevated && IsEditable && Chosen is { } value && value != Now && Setting.Refuses(Battery, value) is null;

    /// <summary>This app changed it and has the value from before.</summary>
    public bool CanUndo => _row.Changes.Of(Battery) is { IsOwn: true } && Setting.Locked(Battery) is null;

    public string? DefaultText => Default is { } value ? Loc.Instance.Format("Default_ChangeTitle", Setting.Info.Text(value)) : null;

    public bool CanSetDefault => IsEditable && Setting.Side(Battery).DiffersFromDefault && Setting.Refuses(Battery, Default!.Value) is null;

    /// <summary>The setting was read again: a new value takes the place of what was chosen.</summary>
    internal void Read()
    {
        if (Now != _now) Take();
        OnPropertyChanged("");
    }

    private void Take()
    {
        _now = Now;
        _selected = Options.FirstOrDefault(o => o.Value == _now);
        _text = _now is { } now ? Plain(now) : "";
    }

    /// <summary>"1 to 5000 (Milliseconds)", in the digits the box takes.</summary>
    internal static string RangeOf(PowerSettingRange range)
    {
        var text = range.Unit.Length > 0 ? Loc.Instance.Format("PowerPlan_RangeUnit", Plain(range.Min), Plain(range.Max), range.Unit) : Loc.Instance.Format("PowerPlan_Range", Plain(range.Min), Plain(range.Max));
        return range.Step > 1 ? Loc.Instance.Format("PowerPlan_RangeSteps", text, Plain(range.Step)) : text;
    }

    private static string Plain(uint value) => value.ToString(CultureInfo.InvariantCulture);

    public override string ToString() => Name;
}
