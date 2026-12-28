using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>Something that can be done with one row, in its menu and in its details.</summary>
/// <param name="Name">What a screen reader says instead of the text, where the text alone does not name the row.</param>
/// <param name="Changes">It changes the PC: off while another change runs.</param>
public sealed record StartAction(string Text, SymbolRegular Icon, ICommand Command, object? Parameter, string? Tip, string? Name, bool Changes)
{
    /// <summary>What a screen reader says.</summary>
    public string Label => Name ?? Text;

    /// <summary>For somebody who knows the registry, a console of Windows or a key of VirusTotal: not in the menu of the simple list.</summary>
    public bool ForFullView { get; init; }

    // What screen readers announce for this item in a list.
    public override string ToString() => Label;
}

/// <summary>What can be done with one row (its menu and its details) and with every ticked one (the bar under the list).</summary>
public sealed partial class StartTable
{
    internal const string ServicesConsole = "services.msc", TasksConsole = "taskschd.msc";

    // ---- the ticks ----

    public bool HasPicks => Picks.Count > 0;

    public string PickedText => Loc.Instance.Format("Tweaks_Picked", Picks.Count);

    /// <summary>The ticked rows can have a switch: programs, tasks and the other places. Services have start types; drivers are only listed.</summary>
    public bool CanSwitch => Tab is not (StartupTab.Services or StartupTab.Drivers);

    public bool HasStartTypes => Tab == StartupTab.Services;

    /// <summary>The start types the bar offers for several services at once.</summary>
    public IReadOnlyList<StartOption> StartTypes => HasStartTypes ? [.. ServiceManager.StartTypes.Select(s => StartOption.Of(s, Loc.Instance.Language))] : [];

    private void PicksChanged()
    {
        if (_picking) return;
        OnPropertyChanged(nameof(HasPicks));
        OnPropertyChanged(nameof(PickedText));
        OnPropertyChanged(nameof(AllPickState));
        _own.PicksChanged();
        _others.PicksChanged();
    }

    private IReadOnlyList<StartLine> Picked => [.. Lines.Where(l => l.IsPicked)];

    /// <summary>Many rows are ticked in one step: what stands over and under the list follows once.</summary>
    private bool _picking;

    private void Pick(IEnumerable<StartLine> lines, bool on)
    {
        _picking = true;
        try
        {
            foreach (var line in lines) line.IsPicked = on;
        }
        finally
        {
            _picking = false;
        }
        PicksChanged();
    }

    internal static bool? PickStateOf(IReadOnlyList<StartLine> lines) => lines.Count(l => l.IsPicked) is > 0 and var picked ? picked == lines.Count ? true : null : false;

    /// <summary>The box in the table's head: every row the list shows is ticked, none is, or some are (null).</summary>
    public bool? AllPickState => HasPicks ? PickStateOf([.. Rows.OfType<StartLine>()]) is true ? true : null : false;

    /// <summary>The box in the table's head: ticks what is left, or clears everything when nothing is left to tick.</summary>
    [RelayCommand]
    private void ToggleAllPicks()
    {
        if (AllPickState == true) ClearPicks();
        else PickAll();
        Announcer.Say(PickedText);
    }

    /// <summary>The whole group, or none of it when all of it is ticked already.</summary>
    [RelayCommand]
    private void PickGroup(object? row)
    {
        if (row is not StartGroup group) return;
        Pick(group.Lines, group.PickState != true);
    }

    /// <summary>Every row the list shows, without those of a closed group.</summary>
    [RelayCommand]
    private void PickAll() => Pick(Rows.OfType<StartLine>(), true);

    [RelayCommand]
    private void ClearPicks()
    {
        var lines = Picked;
        Picks.Clear();
        foreach (var line in lines) line.PickChanged();
    }

    // ---- changing several ----

    [RelayCommand]
    private Task TurnOffAsync() => ChangePickedAsync(Loc.Instance["Start_OffTitle"], line => SwitchOf(line.Row, on: false));

    [RelayCommand]
    private Task TurnOnAsync() => ChangePickedAsync(Loc.Instance["Start_OnTitle"], line => SwitchOf(line.Row, on: true));

    [RelayCommand]
    private Task SetStartAsync(StartOption? type) => type is null ? Task.CompletedTask
        : ChangePickedAsync(Loc.Instance.Format("Start_TypeTitle", type.Text), line => StartTypeOf(line.Row, type.Start));

    /// <summary>Why a ticked row is left out of a change.</summary>
    private enum Left { Already, Protected, Risky, NoDelay, Fixed }

    /// <summary>What a change of several does with one row: undo what Tunero did before, or make the change, or leave it out.</summary>
    /// <param name="After">Read after the undo: the change that is still needed then (an older one stood in its way), or null.</param>
    private sealed record Step(Left? LeftOut = null, TweakDefinition? Undo = null, TweakDefinition? Change = null, Func<TweakDefinition?>? After = null);

    private Step SwitchOf(IStartRow row, bool on)
    {
        if (row is not StartupRow entry || entry.Entry.Enabled is null || entry.IsOwnTask) return new(Left.Fixed);
        if (entry.IsOn == on) return new(Left.Already);
        if (StartupTweaks.Set(entry.Entry, on) is not { } change) return new(entry.IsProtected ? Left.Protected : Left.Fixed);
        // As its switch does (Switching): what this app changed the other way is undone.
        if (StartupTweaks.Set(entry.Entry, !on) is { } opposite && _services.Store.Exists(opposite.Id)) return new(Undo: opposite);
        return change.EffectiveRisk == Risk.Expert && !_owner.ExpertMode ? new(Left.Risky) : new(Change: change);
    }

    private Step StartTypeOf(IStartRow row, ServiceStart start)
    {
        if (row is not ServiceRowVm { Row: var service }) return new(Left.Fixed);
        if (service.Start == start) return new(Left.Already);
        if (service.Protection is not null) return new(Left.Protected);
        var (undo, first) = ServiceStartChanges.EarlierChange(_owner, _services, service, start);
        if (undo is not null) return new(Undo: undo);
        if (start == ServiceStart.AutomaticDelayed && service.NoDelayedStart) return new(Left.NoDelay);
        if (first is not null)
            return new(Undo: first, After: () =>
            {
                var current = service with { Start = _services.Context.Services.GetStartType(ServiceManager.StartTypeOwner(service.Name)) };
                return ServiceManager.Change(current, start);
            });
        return !service.Choices(_owner.ExpertMode).Contains(start) ? new(Left.Risky)
            : ServiceManager.Change(service, start) is { } change ? new(Change: change) : new(Left.Fixed);
    }

    /// <summary>
    /// Changes every ticked row that can be changed, after one confirmation that lists them; rows that stay as they are, are
    /// named in it with the reason. What Tunero had changed the other way is undone first, with a confirmation of its own.
    /// </summary>
    private async Task ChangePickedAsync(string title, Func<StartLine, Step> plan)
    {
        var picked = Picked;
        if (picked.Count == 0) return;
        List<(StartLine Line, Step Step)> steps;
        try
        {
            steps = await Task.Run(() => picked.Select(line => (line, plan(line))).ToList());
        }
        catch (BackupUnreadableException ex)
        {
            // Locked by another process right now: deciding without it could record a changed value as the original.
            _owner.ShowResult(Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
            return;
        }
        var left = LeftOutText(steps.Select(s => (s.Line.Name, s.Step.LeftOut)));
        var undo = steps.Where(s => s.Step.Undo is not null).ToList();
        var change = steps.Select(s => s.Step.Change).OfType<TweakDefinition>().ToList();
        if (undo.Count == 0 && change.Count == 0)
        {
            _owner.ShowResult(left ?? Loc.Instance["Start_NothingToDo"]);
            return;
        }
        var written = false;
        using (_page.OwnChange())
        {
            if (undo.Count > 0)
            {
                var undone = await _owner.Runner.UndoBatchAsync([.. undo.Select(s => s.Step.Undo!)], title, change.Count == 0 ? left : null);
                written = undone.Count > 0;
                // Cancelled: the rest of what was ticked for the same step stays as it is, too.
                if (written)
                    change.AddRange(await Task.Run(() => undo.Where(s => undone.Any(t => t.Id == s.Step.Undo!.Id)).Select(s => s.Step.After?.Invoke()).OfType<TweakDefinition>().ToList()));
                else change.Clear();
            }
            if (change.Count > 0)
            {
                var applied = await _owner.Runner.ApplyBatchAsync(change, title, left ?? "", new ApplyOptions { ChosenByHand = true });
                written |= applied.Count > 0;
            }
        }
        if (!written) return;
        ClearPicks();
        await _page.ReloadAsync();
    }

    /// <summary>The rows a change of several leaves out, by name, a sentence for each reason; null when it takes all.</summary>
    private static string? LeftOutText(IEnumerable<(string Name, Left? Why)> rows)
    {
        var byReason = rows.Where(r => r.Why is not null).ToLookup(r => r.Why!.Value, r => r.Name);
        var texts = new[] { (Left.Protected, "Start_LeftProtected"), (Left.Risky, "Start_LeftRisky"), (Left.NoDelay, "Start_LeftNoDelay"), (Left.Fixed, "Start_LeftFixed"), (Left.Already, "Start_LeftAlready") }
            .Where(x => byReason[x.Item1].Any()).Select(x => Loc.Instance.Format(x.Item2, NamesOf([.. byReason[x.Item1]]))).ToList();
        return texts.Count == 0 ? null : string.Join("\n", texts);
    }

    /// <summary>The names in a sentence. All rows can be ticked, and hundreds of names say no more than the first few and their number.</summary>
    private static string NamesOf(IReadOnlyList<string> names) => names.Count <= NamedRows + 1 ? string.Join(", ", names)
        : Loc.Instance.Format("Activity_AndMore", string.Join(", ", names.Take(NamedRows)), names.Count - NamedRows);

    /// <summary>One more than these is named, too: "and 1 more" takes as much room as the name.</summary>
    private const int NamedRows = 8;

    // ---- reading and copying several ----

    /// <summary>
    /// Reads the signatures of the ticked rows again, from the files as they are now (the list itself remembers the ones of
    /// files that did not change), and names those that are missing or not valid.
    /// </summary>
    [RelayCommand]
    private async Task CheckSignaturesAsync()
    {
        var picked = Picked.Where(l => l.Row.File is not null).ToList();
        if (picked.Count == 0)
        {
            _owner.ShowResult(Loc.Instance["Start_NoFiles"]);
            return;
        }
        var signatures = await Task.Run(() => picked.AsParallel().AsOrdered().WithDegreeOfParallelism(SignatureVerifier.Parallelism).Select(l => ReadSignature(l.Row.File)).ToList());
        foreach (var (line, signature) in picked.Zip(signatures)) line.Show(_page.WithSignature(line.Row, signature));
        Refresh();
        var bad = picked.Where(l => l.Row.LacksSignature).Select(l => l.Name).ToList();
        if (bad.Count == 0) _owner.ShowResult(Loc.Instance.Format("Start_SignaturesGood", picked.Count), InfoBarSeverity.Success);
        else _owner.ShowResult(Loc.Instance.Format("Start_SignaturesBad", picked.Count, NamesOf(bad)), InfoBarSeverity.Warning);
    }

    /// <summary>Who signed a file, read from the file itself; tests give their own.</summary>
    internal Func<string?, SignatureInfo> ReadSignature { get; init; } = SignatureVerifier.Verify;

    /// <summary>The ticked rows as lines with tabs between the columns, for a table or a forum post.</summary>
    [RelayCommand]
    private void CopyList()
    {
        var picked = Picked;
        if (CopyText(ListText(picked))) _owner.ShowResult(Loc.Instance.Format("Start_Copied", picked.Count));
        else _owner.ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }

    /// <summary>Puts a text on the clipboard; false when another program holds it. Tests give their own.</summary>
    internal Func<string, bool> CopyText { get; init; } = ClipboardText.TryCopy;

    internal string ListText(IReadOnlyList<StartLine> lines)
    {
        (string Head, Func<StartLine, string?> Value)[] columns =
        [
            (Heads[nameof(StartColumn.Name)], l => l.Name),
            (Heads[nameof(StartColumn.On)], l => l.Entry is { Entry.Enabled: not null } e ? Loc.Instance[e.IsOn ? "Startup_Enabled" : "Startup_Disabled"] : null),
            .. new[] { StartColumn.State, StartColumn.Start, StartColumn.Place, StartColumn.Last, StartColumn.Next, StartColumn.Publisher, StartColumn.Signature }
                .Select(c => (Heads[c.ToString()], (Func<StartLine, string?>)(l => l.Row.Cell(c)))),
            (Loc.Instance["Start_HeadFile"], l => l.Row.File),
            (Loc.Instance["Start_Location"], l => l.Row.Location),
        ];
        // A column that says nothing about any of them only makes the list wider.
        var used = columns.DistinctBy(c => c.Head).Where(c => lines.Any(l => !string.IsNullOrEmpty(c.Value(l)))).ToList();
        // Names and commands are other programs' words: a spreadsheet must not take one for a formula.
        static string Cell(string? text) => StartupExport.Cell((text ?? "").Replace('\t', ' '), '\t');
        return string.Join(Environment.NewLine, lines.Select(l => string.Join('\t', used.Select(c => Cell(c.Value(l))))).Prepend(string.Join('\t', used.Select(c => c.Head))));
    }

    // ---- one row ----

    /// <summary>
    /// What can be done with a row beside its switch or its start type, in the order of its menu: what looks at it first, what
    /// asks somebody else then, and at the end what changes something.
    /// </summary>
    internal IReadOnlyList<StartAction> ActionsOf(StartLine line)
    {
        List<StartAction> actions = [];
        void Add(string text, SymbolRegular icon, ICommand command, string? tip = null, string? name = null, object? parameter = null, bool changes = false, bool full = false) =>
            actions.Add(new StartAction(Loc.Instance[text], icon, command, parameter ?? line, tip, name, changes) { ForFullView = full });

        if (line.Entry is { IsOwnTask: true }) Add("Startup_OwnTaskLink", SymbolRegular.Settings20, OpenSettingsCommand, Loc.Instance["Startup_OwnTaskTip"]);
        if (line.Row.File is not null) Add("Startup_ShowFile", SymbolRegular.FolderOpen20, ShowFileCommand);
        if (line.Row.RegistryKey is not null) Add("Tweak_OpenRegedit", SymbolRegular.Open20, OpenKeyCommand, full: true);
        if (ConsoleOf(line.Row) is { } console) Add(console == ServicesConsole ? "Start_OpenServices" : "Start_OpenTasks", SymbolRegular.Open20, OpenConsoleCommand, full: true);
        Add("Startup_CopyLocation", SymbolRegular.Copy20, CopyLocationCommand);
        Add("Startup_SearchWeb", SymbolRegular.Globe20, SearchWebCommand, Loc.Instance.Format("Startup_SearchWebTip", line.Row.SearchWords));
        if (line.Row.File is not null)
        {
            // Without a key: the way to where it goes, not an action that fails.
            if (_owner.VirusTotalKey is { Length: > 0 }) Add("Vt_Check", SymbolRegular.ShieldCheckmark20, LookUpCommand, Loc.Instance["Vt_Hint"]);
            else Add("Vt_AddKey", SymbolRegular.ShieldCheckmark20, OpenSettingsCommand, Loc.Instance["Vt_Hint"], full: true);
            if (line.ReportUrl is { } report) Add("Start_OpenReport", SymbolRegular.DocumentSearch20, OpenReportCommand, parameter: report);
        }
        if (line.Entry is { CanDelete: true }) Add("Startup_Delete", SymbolRegular.Delete20, DeleteCommand, Loc.Instance["Startup_DeleteHint"], Loc.Instance.Format("Startup_DeleteName", line.Name), changes: true);
        return actions;
    }

    [RelayCommand]
    private void OpenSettings() => _page.OpenSettings();

    /// <summary>Selects the file in File Explorer (started as the signed-in user, never elevated).</summary>
    [RelayCommand]
    private void ShowFile(StartLine? line)
    {
        if (line is null) return;
        if (line.Row.File is not { } path || !File.Exists(path))
        {
            _owner.ShowResult(Loc.Instance["Startup_FileMissing"], InfoBarSeverity.Warning);
            return;
        }
        _owner.ShowInExplorer(path, _services.Elevation, missingText: Loc.Instance["Startup_FileMissing"]);
    }

    /// <summary>Copies where the entry is registered: the registry key, the folder or the task's path.</summary>
    [RelayCommand]
    private void CopyLocation(StartLine? line)
    {
        if (line is not null && !CopyText(line.Row.Location)) _owner.ShowResult(Loc.Instance["Log_CopyFailed"], InfoBarSeverity.Warning);
    }

    /// <summary>Opens the registry key an entry is registered in; tests give their own.</summary>
    internal Func<Hive, string, bool>? OpenKeyAt { get; init; }

    [RelayCommand]
    private void OpenKey(StartLine? line)
    {
        if (line?.Row.RegistryKey is not { } key) return;
        if (!(OpenKeyAt?.Invoke(key.Hive, key.Path) ?? RegistryEditor.Open(_services.Context.Registry, _services.Elevation, key.Hive, key.Path)))
            _owner.ShowResult(Loc.Instance["Tweak_RegeditNotOpened"], InfoBarSeverity.Warning);
    }

    /// <summary>Windows' own console for this kind of entry; null without one.</summary>
    internal static string? ConsoleOf(IStartRow row) => row switch
    {
        ServiceRowVm => ServicesConsole,
        StartupRow { Entry.Kind: StartupKind.LogonTask } => TasksConsole,
        _ => null,
    };

    /// <summary>Starts a console of Windows; tests give their own.</summary>
    internal Action<string> StartConsole { get; init; } = console =>
        ProcessLauncher.StartDetached(ProcessLauncher.Info(Path.Combine(Environment.SystemDirectory, "mmc.exe"), $"\"{Path.Combine(Environment.SystemDirectory, console)}\"", hidden: false));

    [RelayCommand]
    private void OpenConsole(StartLine? line)
    {
        if (line is null || ConsoleOf(line.Row) is not { } console) return;
        try
        {
            StartConsole(console);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Log.Warn("startup", $"{console}: {ex.Message}");
            _owner.ShowResult(Loc.Instance.Format("Result_Error", console), InfoBarSeverity.Warning);
        }
    }

    /// <summary>
    /// Asks a search engine about an entry, in the signed-in user's browser and only on this click: the file's name and its
    /// maker, which the tooltip shows (docs/PRIVACY.md).
    /// </summary>
    [RelayCommand]
    private void SearchWeb(StartLine? line)
    {
        if (line is not null) _owner.OpenLink(SearchAddress(line.Row.SearchWords));
    }

    internal static string SearchAddress(string words) => "https://duckduckgo.com/?q=" + Uri.EscapeDataString(words);

    /// <summary>Asks VirusTotal about this one file (its hash, with the user's own key).</summary>
    [RelayCommand]
    private Task LookUpAsync(StartLine? line) => line?.Row.File is { } file ? _page.VirusTotal.CheckAsync([file]) : Task.CompletedTask;

    /// <summary>Asks VirusTotal about the ticked rows, or without a tick about every row the list shows, but never about files signed by Microsoft.</summary>
    [RelayCommand]
    private Task LookUpAllAsync()
    {
        if (IsChecking || Lines.Count == 0)
        {
            // Until the signatures are read every file counts as somebody else's: the lookup would send Windows' own, too.
            _page.VirusTotal.Wait();
            return Task.CompletedTask;
        }
        var lines = HasPicks ? Picked : Rows.OfType<StartLine>();
        return _page.VirusTotal.CheckAsync(lines.Where(l => l.Row.IsFromOthers).Select(l => l.Row.File).OfType<string>());
    }

    [RelayCommand]
    private void OpenReport(string? url)
    {
        if (url is not null) _owner.OpenLink(url);
    }

    /// <summary>Deletes the entry through the engine: it is backed up first, and the Changes page puts it back.</summary>
    [RelayCommand]
    private async Task DeleteAsync(StartLine? line)
    {
        if (line?.Entry is not { } row || StartupTweaks.Delete(row.Entry) is not { } change) return;
        // The list is read once, here, and not a second time because something changed.
        bool changed;
        using (_page.OwnChange()) changed = await _owner.Runner.ApplyAsync(change);
        if (changed) await _page.ReloadAsync();
    }
}
