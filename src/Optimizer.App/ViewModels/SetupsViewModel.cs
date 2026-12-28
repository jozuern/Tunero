using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Backup;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Setups;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>One change of a setup: its name, the number the setup gives it, and how it stands on this PC.</summary>
public sealed record SetupLine(string Title, string? Number, string State, bool IsOn)
{
    public SymbolRegular Symbol => IsOn ? SymbolRegular.CheckmarkCircle20 : SymbolRegular.Circle20;

    /// <summary>": 14 days" behind the name, where the setup gives a number.</summary>
    public string NumberText => Number is null ? "" : $": {Number}";

    // What screen readers announce for this item in a list.
    public override string ToString() => string.Join(", ", new[] { Title, Number, State }.OfType<string>());
}

/// <summary>A setup on the page and in the menu of the table: what is in it, and what a switch to it would do now.</summary>
public sealed partial class SetupRow : ObservableObject
{
    internal SetupRow(SetupsViewModel page, SetupPlan plan, StarterSetup? starter, bool isCurrent, string lang)
    {
        (Page, Plan, Starter, IsCurrent) = (page, plan, starter, isCurrent);
        var toDo = plan.Apply.Together.Concat(plan.Apply.OneByOne).Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var left = plan.Apply.Skipped.Where(s => s.Reason != SkipReason.AlreadySet).DistinctBy(s => s.Tweak?.Id ?? s.Name).ToDictionary(s => s.Tweak?.Id ?? s.Name, StringComparer.Ordinal);
        Lines = plan.Setup.Changes.DistinctBy(c => c.TweakId).Select(c =>
        {
            var tweak = ChangeTransfer.Resolve(page.Catalog, c.TweakId);
            var skipped = left.GetValueOrDefault(tweak?.Id ?? c.TweakId);
            var on = skipped is null && !toDo.Contains(tweak?.Id ?? c.TweakId);
            return new SetupLine(tweak is null ? c.TweakId : ChangeRunner.TitleOf(tweak, lang), c.Value is { } number ? tweak?.Value?.Text(lang, number) : null,
                skipped is not null ? ImportChecklist.ReasonOf(skipped, lang) : Loc.Instance[on ? "Setups_LineOn" : "Setups_LineToDo"], on);
        }).OrderBy(l => l.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        var parts = new List<string> { Loc.Instance.Format("Setups_Count", Lines.Count) };
        if (toDo.Count > 0) parts.Add(Loc.Instance.Format("Setups_ToDo", toDo.Count));
        // Before "The others are on.", which speaks of what is left.
        if (left.Count > 0) parts.Add(Loc.Instance.Format("Setups_NotHere", left.Count));
        if (toDo.Count == 0 && left.Count < Lines.Count) parts.Add(Loc.Instance[left.Count == 0 ? "Setups_AllOn" : "Setups_RestOn"]);
        if (plan.Undo.Count > 0) parts.Add(Loc.Instance.Format("Setups_TakesBack", plan.Undo.Count));
        Summary = string.Join(" ", parts);
    }

    public SetupsViewModel Page { get; }
    internal SetupPlan Plan { get; }

    /// <summary>The suggestion it is; null for one the user saved.</summary>
    internal StarterSetup? Starter { get; }

    public Setup Setup => Plan.Setup;
    public string Name => Setup.Name;
    public bool IsOwn => Starter is null;
    public SymbolRegular Symbol => IsOwn ? SymbolRegular.Options24 : Starter!.Id == "play" ? SymbolRegular.Games24 : SymbolRegular.Lightbulb24;

    /// <summary>The one switched to last on this account.</summary>
    public bool IsCurrent { get; }

    /// <summary>"In use" is said only while all of it still is: with something left to change, that something changed since.</summary>
    public string? UseText => !IsCurrent ? null : Loc.Instance[CanSwitch ? "Setups_Changed" : "Setups_InUse"];
    public string? UseTip => !IsCurrent ? null : Loc.Instance[CanSwitch ? "Setups_ChangedTip" : "Setups_InUseTip"];

    /// <summary>"Tweaks: 8. To change: 3."</summary>
    public string Summary { get; }

    public IReadOnlyList<SetupLine> Lines { get; }

    /// <summary>There is something to turn on or to take back.</summary>
    public bool CanSwitch => !Plan.IsEmpty;

    public bool IsElevated => Page.IsElevated;
    public string SwitchName => Loc.Instance.Format("Setups_SwitchTo", Name);
    public string MoreName => Loc.Instance.Format("Common_OptionsFor", Name);

    [ObservableProperty] private bool _isOpen;

    // What screen readers announce for this item in a list.
    public override string ToString() => $"{Name}. {Summary}";
}

/// <summary>A line of the menu beside the table's filter: a setup to switch to, or (without one) the way to the page.</summary>
public sealed record SetupMenuLine(string Text, SetupRow? Row, IRelayCommand Command)
{
    /// <summary>"In use" or "On already" beside the name.</summary>
    public string? Note => Row is null ? null : Row.IsCurrent ? Row.UseText : Row.CanSwitch ? null : Loc.Instance["Setups_IsOn"];

    public bool IsEnabled => Row is null or { CanSwitch: true, IsElevated: true };

    // What screen readers announce for this item in a list.
    public override string ToString() => Row?.ToString() ?? Text;
}

/// <summary>The line in that menu between the setups and the rest.</summary>
public sealed record SetupMenuBreak;

/// <summary>
/// Windows tweaks, Setups: groups of tweaks under a name. Saving one changes nothing on the PC; a switch turns on what is in
/// it and takes back what the setup before turned on (<see cref="SetupPlan"/>), after one question that lists both.
/// </summary>
public sealed partial class SetupsViewModel : PageViewModel
{
    private readonly IDialogs _dialogs;
    private readonly SetupStore _store;

    public SetupsViewModel(IPageHost owner, IDialogs dialogs) : base(owner)
    {
        _dialogs = dialogs;
        _store = new SetupStore(owner.Services.Store, owner.Services.Catalog, AppInfo.Text, owner.Services.Os.BuildString);
    }

    /// <summary>The menu beside the filter of the table lists them too.</summary>
    protected override IReadOnlyList<Page> ShownOn => [Page.Setups, Page.Tweaks];

    /// <summary>What a setup would change depends on the PC's facts.</summary>
    protected override bool UsesProfile => true;

    /// <summary>Any change can be one of a setup.</summary>
    protected override bool AffectedBy(TweakDefinition? change) => true;

    internal TweakCatalog Catalog => Owner.Services.Catalog;
    public bool IsElevated => Owner.Services.Elevation.IsElevated;

    /// <summary>The states of the last scan, for a setup from what Tunero turned on.</summary>
    internal Func<IReadOnlyList<TweakStatus>> States { get; init; } = () => [];

    /// <summary>Ticks the tweaks of a setup in the table to change what is in it.</summary>
    internal Action<Setup> OpenInTable { get; init; } = _ => { };

    /// <summary>Goes to the table, and to this page.</summary>
    internal Action OpenTable { get; init; } = () => { };
    internal Action OpenPage { get; init; } = () => { };

    public ObservableCollection<SetupRow> Own { get; } = [];
    public ObservableCollection<SetupRow> Starters { get; } = [];

    /// <summary>Both and the way to the page, for the menu of the table.</summary>
    public ObservableCollection<object> Menu { get; } = [];

    /// <summary>Read, and there is none of the user's own.</summary>
    [ObservableProperty] private bool _hasNoOwn;

    [ObservableProperty] private bool _hasStarters;

    protected override Task LoadAsync() => FillAsync(null);

    /// <param name="open">The one to show open, for example after it was saved.</param>
    private async Task FillAsync(string? open)
    {
        var (facts, lang) = (Owner.Facts, Lang);
        var engine = Owner.Services.Engine;
        var (own, starters, current) = await Task.Run(() =>
        {
            var saved = _store.All();
            // One saved under the name of a suggestion takes its place.
            var taken = saved.Select(s => StarterSetup.Find(s.Name)?.Id).OfType<string>().ToHashSet(StringComparer.Ordinal);
            return (saved.Select(s => SetupPlan.Read(s, engine, Catalog, facts)).ToList(),
                StarterSetup.All.Where(s => !taken.Contains(s.Id)).Select(s => (Starter: s, Plan: SetupPlan.Read(s.ToSetup(lang), engine, Catalog, facts))).ToList(), _store.Current);
        });
        Show(own, starters, current, open);
    }

    private void Show(IReadOnlyList<SetupPlan> own, IReadOnlyList<(StarterSetup Starter, SetupPlan Plan)> starters, string? current, string? open)
    {
        var opened = Own.Concat(Starters).Where(r => r.IsOpen).Select(r => r.Name).Append(open).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        SetupRow Row(SetupPlan plan, StarterSetup? starter) => new(this, plan, starter, Setup.SameName(plan.Setup.Name, current), Lang) { IsOpen = opened.Contains(plan.Setup.Name) };
        Replace(Own, own.Select(p => Row(p, null)));
        Replace(Starters, starters.Select(s => Row(s.Plan, s.Starter)));
        Replace(Menu, [.. Own.Concat(Starters).Select(r => new SetupMenuLine(r.Name, r, SwitchCommand)), new SetupMenuBreak(), new SetupMenuLine(Loc.Instance["Setups_MenuManage"], null, ShowPageCommand)]);
        HasNoOwn = Own.Count == 0;
        HasStarters = Starters.Count > 0;

        static void Replace<T>(ObservableCollection<T> list, IEnumerable<T> rows)
        {
            var now = rows.ToList();
            list.Clear();
            foreach (var row in now) list.Add(row);
        }
    }

    // ---- switching ----

    [RelayCommand]
    private Task SwitchAsync(SetupRow? row) => row is null ? Task.CompletedTask : Owner.Runner.InTurnAsync(async () =>
    {
        // Read again: the row can be older than the last change of another program.
        var facts = Owner.Facts;
        var plan = await Task.Run(() => SetupPlan.Read(row.Setup, Owner.Services.Engine, Catalog, facts));
        await Owner.Runner.SwitchSetupAsync(plan);
    });

    // ---- saving ----

    /// <summary>A setup of everything Tunero turned on and that is on now.</summary>
    [RelayCommand]
    private Task SaveMineAsync() => Owner.Runner.InTurnAsync(async () =>
    {
        var states = States();
        var mine = Setup.Of("", Setup.MadeByTunero(states));
        if (mine.Changes.Count > 0) await SaveAsync(mine, Loc.Instance["Setups_MineName"]);
        else Owner.ShowResult(Loc.Instance[states.Count == 0 ? "TweakSet_Reading" : "Setups_NoneMine"]);
    });

    /// <summary>Asks for the name and saves; false when the user cancelled or the folder refused.</summary>
    /// <param name="name">The name to begin with.</param>
    /// <param name="edited">The setup whose content was changed: saving under its name is what is wanted and needs no hint.</param>
    internal async Task<bool> SaveAsync(Setup setup, string name, string? edited = null)
    {
        var answer = _dialogs.AskName(new NameQuestion(Loc.Instance["Setups_SaveTitle"], Loc.Instance.Format("Setups_SaveText", setup.Changes.Count), Loc.Instance["Setups_NameLabel"],
            edited ?? _store.FreeName(name), Loc.Instance["Common_Save"],
            typed => Setup.CleanName(typed) is not { } clean ? new(false)
                : !Setup.SameName(clean, edited) && _store.Get(clean) is not null ? new(true, Loc.Instance["Setups_NameReplaces"]) : new(true)));
        if (Setup.CleanName(answer) is not { } chosen) return false;
        return await WriteAsync(() => _store.Save(setup with { Name = chosen }), chosen, Loc.Instance.Format("Setups_Saved", chosen), open: Owner.CurrentPage == Page.Setups);
    }

    [RelayCommand]
    private async Task RenameAsync(SetupRow? row)
    {
        if (row is not { IsOwn: true }) return;
        var answer = _dialogs.AskName(new NameQuestion(Loc.Instance["Setups_RenameTitle"], null, Loc.Instance["Setups_NameLabel"], row.Name, Loc.Instance["Setups_Rename"],
            typed => Setup.CleanName(typed) is not { } clean ? new(false)
                : !Setup.SameName(clean, row.Name) && _store.Get(clean) is not null ? new(false, Loc.Instance["Setups_NameTaken"]) : new(true)));
        if (Setup.CleanName(answer) is not { } chosen || chosen == row.Name) return;
        await WriteAsync(() =>
        {
            if (!_store.Rename(row.Name, chosen)) throw new IOException(Loc.Instance["Setups_NameTaken"]);
        }, chosen, Loc.Instance.Format("Setups_Renamed", chosen), open: row.IsOpen);
    }

    [RelayCommand]
    private async Task DeleteAsync(SetupRow? row)
    {
        if (row is not { IsOwn: true }) return;
        if (!_dialogs.Ask(Loc.Instance.Format("Setups_DeleteTitle", row.Name), Loc.Instance["Setups_DeleteText"], Loc.Instance["Setups_Delete"])) return;
        await WriteAsync(() => _store.Delete(row.Name), row.Name, Loc.Instance.Format("Setups_Deleted", row.Name), open: false);
    }

    [RelayCommand]
    private void Edit(SetupRow? row)
    {
        if (row is not null) OpenInTable(row.Setup);
    }

    [RelayCommand]
    private void ShowTable() => OpenTable();

    [RelayCommand]
    private void ShowPage() => OpenPage();

    // ---- files ----

    [RelayCommand]
    private async Task ExportAsync(SetupRow? row)
    {
        if (row is null) return;
        var name = string.Join("_", row.Name.Split(Path.GetInvalidFileNameChars())) + ChangeTransfer.Extension;
        if (_dialogs.PickSaveFile(name, Loc.Instance["Transfer_FileType"], ChangeTransfer.Extension) is not { } path) return;
        try
        {
            var text = ChangeTransfer.Serialize(row.Setup.ToFile(Catalog, AppInfo.Text, Owner.Services.Os.BuildString));
            await Task.Run(() => SafeDelete.WriteReplacing(path, text));
            Owner.ShowResult(Loc.Instance.Format("Setups_Exported", row.Name, Path.GetFileName(path)), InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Failed(ex);
        }
    }

    /// <summary>A file becomes a setup of its own, never in place of one that is there. It changes nothing on the PC.</summary>
    [RelayCommand]
    private async Task ImportAsync()
    {
        if (_dialogs.PickOpenFile(Loc.Instance["Transfer_FileType"], ChangeTransfer.ImportPattern) is not { } path) return;
        TransferFile? file;
        try
        {
            file = await ChangeTransfer.ReadFileAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Failed(ex);
            return;
        }
        var setup = file is null ? null : Setup.FromFile(file, Path.GetFileNameWithoutExtension(path));
        if (setup is not { Changes.Count: > 0 })
        {
            Owner.ShowResult(Loc.Instance[setup is null ? "Transfer_Invalid" : "Setups_ImportEmpty"], InfoBarSeverity.Warning);
            return;
        }
        var name = _store.FreeName(setup.Name);
        await WriteAsync(() => _store.Save(setup with { Name = name }), name, Loc.Instance.Format("Setups_Imported", name), open: true);
    }

    /// <summary>Writes to the folder of the setups, shows the list as it is then and says what was done.</summary>
    private async Task<bool> WriteAsync(Action write, string name, string done, bool open)
    {
        try
        {
            await Task.Run(write);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Failed(ex);
            return false;
        }
        // A load that runs already may have read the folder before this.
        await Loading;
        await FillAsync(open ? name : null);
        Owner.ShowResult(done, InfoBarSeverity.Success);
        return true;
    }

    private void Failed(Exception ex)
    {
        Log.Warn("setups", $"not written or read: {ex.Message}");
        Owner.ShowResult(ex is LinkedFolderException linked ? Loc.Instance.Format("Export_LinkedFolder", linked.Folder) : Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
    }

    // ---- pictures ----

    /// <summary>Two setups nobody saved, for --setups-demo and --smoke: one in use, the first open. Nothing is written.</summary>
    internal async Task ShowDemoAsync()
    {
        await Loading;
        var (facts, lang, engine) = (Owner.Facts, Lang, Owner.Services.Engine);
        Setup[] demo =
        [
            new(lang == "de" ? "Büro" : "Office", [new("explorer.fileExtensions"), new("privacy.suggestionsOff"), new("explorer.classicContextMenu"), new("updates.featureUpdatesDeferred", 90)]),
            new(lang == "de" ? "Spieleabend" : "Game night", [new("gpu.gameMode"), new("power.gamingPlan"), new("input.mouseAccelOff"), new("gpu.windowedOptimizations")]),
        ];
        var plans = await Task.Run(() => demo.Select(s => SetupPlan.Read(s, engine, Catalog, facts)).ToList());
        Show(plans, Starters.Select(r => (r.Starter!, r.Plan)).ToList(), demo[1].Name, demo[1].Name);
    }
}
