using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Findings;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Appearance;
using Page = Optimizer.App.ViewModels.Page;

namespace Optimizer.App;

/// <summary>
/// The developer switch --smoke: goes through the whole window as a user would, without a picture, and fails when anything
/// went wrong on the way. No other test goes through all of the window, so a page that throws when it opens, a row whose click ends in
/// "Something went wrong" or a binding to a property that is gone shows up only here. It only reads: every dialog is shown
/// and closed, nothing is confirmed, and no switch or button that changes the PC is touched.
/// </summary>
public partial class App
{
    // A developer run (--screenshot, --perf, --smoke): nobody sits in front of it, so an unhandled exception decides its exit
    // code instead of opening a question.
    private bool _developerRun;

    /// <summary>The unhandled exceptions of a developer run, by their root cause.</summary>
    private readonly List<string> _unhandled = [];

    private SmokeLog? _smoke;

    /// <summary>What went wrong in a smoke run, each with the step it happened in; the same message counts once per step.</summary>
    private sealed class SmokeLog
    {
        private readonly object _lock = new();
        private readonly Dictionary<(string Step, string Text), int> _errors = [];
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        private readonly List<string> _steps = [];
        private readonly string _language = Loc.Instance.Language;
        private string _step = "start";
        private TimeSpan _stepStart;

        /// <summary>How long the current step has been running.</summary>
        public TimeSpan StepTime
        {
            get
            {
                lock (_lock) return _watch.Elapsed - _stepStart;
            }
        }

        public void Step(string name)
        {
            lock (_lock)
            {
                _step = name;
                _stepStart = _watch.Elapsed;
                _steps.Add($"{_watch.Elapsed.TotalSeconds,6:0.0} s  {name}");
            }
        }

        public void Error(string text)
        {
            lock (_lock) _errors[(_step, text)] = _errors.GetValueOrDefault((_step, text)) + 1;
        }

        public bool Failed
        {
            get
            {
                lock (_lock) return _errors.Count > 0;
            }
        }

        public string Report()
        {
            lock (_lock)
            {
                var text = new StringBuilder();
                text.AppendLine($"Tunero {AppInfo.Text}, Windows {BuildInfo.Read().BuildString}, elevated: {DataPaths.ProcessIsElevated}, started in {_language}");
                text.AppendLine($"Errors: {_errors.Count}, steps: {_steps.Count}").AppendLine();
                foreach (var ((step, error), count) in _errors) text.AppendLine($"[{step}] {(count > 1 ? $"{count} times: " : "")}{error}");
                if (_errors.Count > 0) text.AppendLine();
                foreach (var step in _steps) text.AppendLine(step);
                return text.ToString();
            }
        }
    }

    /// <summary>WPF's messages about bindings and resources, which otherwise go to a debugger only.</summary>
    private sealed class SmokeListener(SmokeLog log, string kind) : TraceListener
    {
        public override void TraceEvent(TraceEventCache? cache, string source, TraceEventType type, int id, string? message)
        {
            if (BindingMessages.Problem(message ?? "") is { } problem) log.Error($"{kind}: {problem}");
        }

        public override void TraceEvent(TraceEventCache? cache, string source, TraceEventType type, int id, string? format, params object?[]? args) =>
            TraceEvent(cache, source, type, id, args is { Length: > 0 } && format is not null ? string.Format(format, args) : format);

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
        }
    }

    /// <summary>Listens from before the window is built. Later messages of the same binding are not repeated by WPF.</summary>
    private void StartSmoke()
    {
        _smoke = new SmokeLog();
        PresentationTraceSources.Refresh();
        Listen(PresentationTraceSources.DataBindingSource, SourceLevels.Error, "binding");
        Listen(PresentationTraceSources.ResourceDictionarySource, SourceLevels.Warning, "resource");
        void Listen(TraceSource source, SourceLevels level, string kind)
        {
            source.Listeners.Add(new SmokeListener(_smoke, kind));
            source.Switch.Level = level;
        }
    }

    /// <summary>The run, its report and the exit code: 1 when anything went wrong on the way.</summary>
    private async Task RunSmokeAsync(MainViewModel vm, MainWindow window, AppServices services, Task preload, string path)
    {
        var smoke = _smoke!;
        WatchSmoke(smoke, path);
        await StepAsync("pages read in the background", () => preload);
        await StepAsync("pages built ahead", () => window.BuildPagesAheadAsync(Settled));
        await SmokePagesAsync(vm, window);
        await SmokeSearchAsync(vm, window);
        await SmokeDialogsAsync(vm, window, services);
        await SmokeNoticesAsync(vm, window);

        // Rows and texts are built again for the other language, and brushes are looked up again for the other theme: with a
        // page and its details open, then once more through every page.
        var language = Loc.Instance.Language == "de" ? "en" : "de";
        await StepAsync($"language {language}", async () =>
        {
            vm.CurrentPage = Page.Overview;
            vm.SelectedItem = vm.Findings.FirstOrDefault();
            await Settled();
            Loc.Instance.SetLanguage(language);
            await PagesReadAsync(vm.Pages);
        });
        var theme = ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Dark ? "Light" : "Dark";
        await StepAsync($"theme {theme}", async () =>
        {
            ApplyTheme(theme, save: false);
            await Settled();
        });
        await SmokePagesAsync(vm, window);
        await StepAsync("rescan", async () =>
        {
            await vm.ScanAsync();
            await vm.AfterChangeAsync();
            await Settled();
        });
        await StepAsync("nothing keeps drawing", () => SmokeStillAsync(vm));
        // A task that failed with nobody waiting for it is reported when it is collected.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        await Task.Delay(200);

        EndDeveloperRun(WriteSmokeReport(smoke, path) ? 0 : 1);
    }

    /// <summary>Writes the report; true when nothing went wrong and it was written.</summary>
    private static bool WriteSmokeReport(SmokeLog smoke, string path)
    {
        foreach (var entry in Log.Snapshot(Log.MaxEntries).Where(e => e is { Level: LogLevel.Error, Source: "ui" }))
            smoke.Error($"log at {entry.Time:HH:mm:ss}: {entry.Message} {entry.Data}");
        try
        {
            using var file = OutputFile(path);
            using var writer = new StreamWriter(file, new UTF8Encoding(false));
            writer.Write(smoke.Report());
            return !smoke.Failed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("app", "smoke report not written", ex);
            return false;
        }
    }

    /// <summary>
    /// Ends a run whose step no longer comes to an end, with the report so far: after an exception in the middle of WPF's
    /// layout the window can stay busy for good, and the run would only be seen to hang.
    /// </summary>
    private void WatchSmoke(SmokeLog smoke, string path) => new Thread(() =>
    {
        while (smoke.StepTime < (_unhandled.Count > 0 ? TimeSpan.FromSeconds(30) : TimeSpan.FromMinutes(5))) Thread.Sleep(500);
        smoke.Error("the step did not end");
        WriteSmokeReport(smoke, path);
        Environment.Exit(1);
    }) { IsBackground = true, Name = "smoke watch" }.Start();

    /// <summary>One step of the run, named in the report. An exception in it is an error of that step; the run goes on with the next.</summary>
    private async Task StepAsync(string name, Func<Task> step)
    {
        _smoke!.Step(name);
        try
        {
            await step();
        }
        catch (Exception ex)
        {
            _smoke.Error($"stopped: {ex}");
        }
    }

    private async Task Settled() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>
    /// A page nobody touches draws nothing. An animation that runs on in a hidden part (a progress ring that started again when
    /// its page was opened a second time) redraws the window at the speed of the screen until the app closes, unseen.
    /// </summary>
    private async Task SmokeStillAsync(MainViewModel vm)
    {
        foreach (var page in PageRegistry.All)
        {
            vm.CurrentPage = page.Id;
            await PagesReadAsync(page.ViewModels(vm));
            // The transitions of opening a page (a switch, a folding part) end first.
            await Task.Delay(500);
            var frames = 0;
            DispatcherHookEventHandler count = (_, e) => frames += e.Operation.Priority == DispatcherPriority.Render ? 1 : 0;
            Dispatcher.Hooks.OperationCompleted += count;
            await Task.Delay(300);
            Dispatcher.Hooks.OperationCompleted -= count;
            if (frames > 5) _smoke!.Error($"{page.Id} keeps drawing: {frames} frames in 0.3 s");
        }
    }

    /// <summary>Waits for the pages' reads. One that hangs is an error of its own, not a run without an end.</summary>
    private async Task PagesReadAsync(IEnumerable<PageViewModel> pages)
    {
        foreach (var page in pages)
        {
            if (await Task.WhenAny(page.Loading, Task.Delay(TimeSpan.FromMinutes(4))) != page.Loading) _smoke!.Error($"{page.GetType().Name} still loads after 4 minutes");
        }
        await Settled();
    }

    /// <summary>Every page and tab: opened, every folded part opened, scrolled to its end, its menu shown, and one row of each kind selected.</summary>
    private async Task SmokePagesAsync(MainViewModel vm, MainWindow window)
    {
        vm.ShowChecks(null);
        vm.ShowIgnored = true;
        // Everything the page can list, the Expert tweaks too (for this run only, nothing is saved).
        vm.SetExpertModeForSession(true);
        vm.TweakViewMode = TweakView.All;
        foreach (var page in PageRegistry.All)
        {
            await StepAsync($"page {page.Id}", async () =>
            {
                vm.CurrentPage = page.Id;
                await PagesReadAsync(page.ViewModels(vm));
                if (page.Id == Page.Tweaks) vm.OpenAllTweakGroupsCommand.Execute(null);
                if (page.Id is Page.Startup or Page.Services)
                    foreach (var table in new[] { vm.Startup.Programs, vm.Startup.Drivers, vm.Startup.Places, vm.ServicesPage.ServiceTable, vm.ServicesPage.TaskTable })
                        foreach (var group in table.Rows.OfType<StartGroup>().Where(g => !g.IsExpanded).ToList()) table.GroupCommand.Execute(group);
                // A finished measurement of a made-up PC: this run records nothing, and without one there is no table.
                if (page.Id == Page.DriverDelays) vm.Delays.ShowDemo();
                if (page.Id == Page.PowerPlan) vm.PowerPlan.ShowHidden = true;
                if (page.Tabs is null) await SmokeViewAsync(window, page);
            });
            for (var tab = 0; tab < page.Tabs?.Count; tab++)
            {
                var open = tab;
                await StepAsync($"page {page.Id}, tab {tab}", async () =>
                {
                    page.Tabs.Set(vm, open);
                    await SmokeViewAsync(window, page);
                });
            }
            if (page.Id == Page.Symptoms)
                foreach (var symptom in vm.Symptoms.Groups.SelectMany(g => g.Tiles).Select(t => t.Id).ToList())
                    await StepAsync($"symptom {symptom}", async () =>
                    {
                        vm.OpenSymptoms(symptom);
                        await SmokeViewAsync(window, page);
                    });
            foreach (var (kind, row) in RowsOfEachKind(vm, page.Id))
                await StepAsync($"page {page.Id}, details of {kind}", async () =>
                {
                    vm.SelectedItem = row;
                    await row.MarkdownAsync();
                    await Settled();
                    Hear(window.DetailsPane, "details", firstLevel: 2);
                    await ScrollToTheEndAsync(window.DetailsPane);
                    vm.CloseInspectorCommand.Execute(null);
                    await Settled();
                });
        }
    }

    /// <summary>What a page shows now: every folded part opened, scrolled to the end, its menus shown.</summary>
    private async Task SmokeViewAsync(MainWindow window, PageInfo page)
    {
        await Settled();
        var view = (FrameworkElement)window.GetService(page.View)!;
        foreach (var part in Descendants<Expander>(view).Where(e => e is { IsVisible: true, IsEnabled: true }).ToList()) part.IsExpanded = true;
        await Settled();
        // With the place's name and its sections, which stand over the page.
        Hear(window.Area, page.Id.ToString());
        await ScrollToTheEndAsync(view);
        await ShowMenuAsync(view);
    }

    /// <summary>What a keyboard or screen reader user meets there (<see cref="AccessAudit"/>): each problem is an error of this step.</summary>
    private void Hear(FrameworkElement view, string where, int firstLevel = 1)
    {
        foreach (var problem in AccessAudit.Problems(view, firstLevel)) _smoke!.Error($"{where}: {problem}");
    }

    /// <summary>One row for each way a row can look and act, among those the page lists.</summary>
    private static List<(string Kind, InspectorItem Row)> RowsOfEachKind(MainViewModel vm, Page page)
    {
        IEnumerable<InspectorItem?> rows = page switch
        {
            Page.Overview => vm.Findings.Cast<InspectorItem?>().Concat(vm.IgnoredItems),
            Page.Tweaks => vm.Tweaks,
            Page.Games => vm.Games.DeviceTweaks.Concat(vm.Games.GpuTweaks).Append<InspectorItem?>(vm.GameAccess),
            Page.Tools => vm.Network.DnsOptions,
            Page.Health => vm.Health.AllRows,
            Page.Startup => vm.Startup.Tables.SelectMany(OneOfEachKind),
            Page.Services => vm.ServicesPage.Tables.SelectMany(OneOfEachKind),
            Page.DriverDelays => vm.Delays.Rows,
            Page.PowerPlan => vm.PowerPlan.Rows.OfType<PowerSettingRow>(),
            _ => [],
        };
        return rows.OfType<InspectorItem>().Select(row => (Kind: row switch
            {
                FindingItemViewModel f => $"{f.Finding.Kind} {f.Finding.Status}{(f.Fix is null ? "" : " with a fix")}{(f.IsIgnored ? " ignored" : "")}",
                TweakItemViewModel t => $"{t.Status_.State} {t.Tweak.EffectiveRisk}{(t.HasBackup ? " by Tunero" : "")}{(t.OffersWindowsDefault ? " with a default" : "")} {t.Tweak.Id.Split('.')[0]}",
                StartDetails d => $"{d.Table.Tab} {KindOf(d.Line)}",
                PowerSettingRow { Sides: [var side, ..] } p => $"power setting {(side.IsNumber ? "number" : side.IsChoice ? "choice" : "read only")}{(p.IsMine ? " by Tunero" : "")}{(side.CanSetDefault ? " with a default" : "")}",
                _ => row.GetType().Name,
            }, Row: row))
            .DistinctBy(x => x.Kind).ToList();

        static IEnumerable<InspectorItem> OneOfEachKind(StartTable table) => table.Lines.DistinctBy(KindOf).Select(line => new StartDetails(table, line));
        static string KindOf(StartLine line) => $"{(line.Switch is not null ? "with a switch" : line.Service is { CanChoose: true } ? "with a choice" : line.IsLocked ? "locked" : "listed")}{(line.NeedsAttention ? " to look at" : "")}{(line.Entry is { CanDelete: true } ? " to delete" : "")}";
    }

    /// <summary>In steps of a view, so a list that builds its rows as they come into view builds each; then back up in one jump and down again.</summary>
    private async Task ScrollToTheEndAsync(FrameworkElement view)
    {
        foreach (var viewer in Descendants<ScrollViewer>(view).Where(v => v is { IsVisible: true, ScrollableHeight: > 0 }).ToList())
        {
            // A list of thousands of rows (services, tasks) is sampled: at most 40 stops.
            var stop = Math.Max(viewer.ViewportHeight, viewer.ScrollableHeight / 40);
            while (stop > 0 && viewer.VerticalOffset < viewer.ScrollableHeight - 0.5)
            {
                var before = viewer.VerticalOffset;
                viewer.ScrollToVerticalOffset(before + stop);
                await Settled();
                if (viewer.VerticalOffset <= before) break;
            }
            viewer.ScrollToTop();
            await Settled();
            viewer.ScrollToEnd();
            await Settled();
            viewer.ScrollToTop();
        }
    }

    /// <summary>The menu of the first row that has one and of the page header's button: their commands are bound only while they are open.</summary>
    private async Task ShowMenuAsync(FrameworkElement view)
    {
        var buttons = Descendants<Button>(view).Where(b => b.IsVisible).ToList();
        var ofRow = buttons.Where(b => b.ContextMenu is not null).Take(1).Select(b => (Button: b, Menu: b.ContextMenu));
        var ofHeader = buttons.OfType<Wpf.Ui.Controls.DropDownButton>().Where(b => b.Flyout is ContextMenu).Select(b => (Button: (Button)b, Menu: (ContextMenu)b.Flyout!));
        foreach (var (button, menu) in ofRow.Concat(ofHeader).ToList())
        {
            menu.PlacementTarget = button;
            menu.IsOpen = true;
            await Settled();
            menu.IsOpen = false;
            await Settled();
        }
    }

    /// <summary>The results popup for a few words, and the way from one result of each kind to its page.</summary>
    private async Task SmokeSearchAsync(MainViewModel vm, MainWindow window)
    {
        var opened = new HashSet<(SearchKind, string)>();
        foreach (var words in new[] { "defender", "game", "driver", "update", "dns", "leistung", "profil", "treibr", "no such thing at all" })
        {
            await StepAsync($"search {words}", async () =>
            {
                vm.GlobalSearch = words;
                await vm.SearchDone;
                await Settled();
            });
            // What is left out of Tunero opens a web page, a Windows setting its page of Windows Settings: only shown here.
            foreach (var result in vm.SearchResults.Where(r => r.Result.Kind is not (SearchKind.NotIncluded or SearchKind.WindowsSetting) && opened.Add((r.Result.Kind, r.Result.Page))).ToList())
                await StepAsync($"search {words}, open {result.Result.Kind} {result.Result.ItemId ?? result.Title}", async () =>
                {
                    vm.OpenSearchResultCommand.Execute(result);
                    await PagesReadAsync(PageRegistry.Of(vm.CurrentPage).ViewModels(vm));
                    vm.SelectedItem = null;
                });
        }
        // Every tool and setting the search knows by name: the card or heading is on its page and takes the focus.
        foreach (var (kind, page, titleKey, _, _) in SearchIndex.PageEntries.Where(e => e.Kind != SearchKind.Page))
            await StepAsync($"search, {titleKey} on {page}", async () =>
            {
                var title = Loc.Instance[titleKey];
                vm.ResultOpen = false;
                var wanted = new SearchResult(kind, page, titleKey, title, "", 1, null);
                vm.OpenSearchResultCommand.Execute(new SearchResultItem(wanted, ""));
                await PagesReadAsync(PageRegistry.Named(page)!.ViewModels(vm));
                for (var wait = 0; wait < 20 && window.LandedOn != title && !window.HidesPlace(wanted); wait++) await Task.Delay(100);
                // The part is missing in this PC, and the result bar says so; it shows only later (nothing to undo yet); the steps of the
                // Overview have a place of their own.
                if (window.LandedOn != title && !vm.ResultOpen && !window.HidesPlace(wanted) && titleKey != "Advisor_Title") _smoke!.Error($"\"{title}\" was not found on the page");
            });
        await StepAsync("the headings and parts by keyboard", () => SmokeKeysAsync(vm, window));
        await StepAsync("the navigation in a low window with large text", () => SmokeLowWindowAsync(vm, window));
        // The group is far down the list, and the list builds only the rows in view.
        foreach (var group in new[] { "privacy", "desktop" })
            await StepAsync($"search, the tweak group {group} comes into view", async () =>
            {
                vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Page, nameof(Page.Tweaks), $"Tweaks_Section{char.ToUpperInvariant(group[0])}{group[1..]}", "", "", 1, null), ""));
                await Settled();
                var heading = Descendants<TableRow>(window).FirstOrDefault(c => c is { IsVisible: true, DataContext: TweakGroupRow row } && row.Key == group);
                if (heading is null || !heading.IsFocused) _smoke!.Error($"the heading is {(heading is null ? "not in view" : "without the focus")}");
            });
        vm.GlobalSearch = "";
        vm.TweakSearch = "";
        vm.SearchResultsOpen = false;
        await Settled();
    }

    /// <summary>Ctrl+Down reaches every heading of every page, one after the other, and F6 every part of the window that shows.</summary>
    private async Task SmokeKeysAsync(MainViewModel vm, MainWindow window)
    {
        foreach (var page in PageRegistry.All)
        {
            vm.CurrentPage = page.Id;
            await PagesReadAsync(page.ViewModels(vm));
            for (var wait = 0; wait < 20 && window.LandedOn is null; wait++) await Task.Delay(50);
            var headings = Headings.Of(window.Area);
            object? Focus() => System.Windows.Input.FocusManager.GetFocusedElement(window);
            if (headings.Count == 0 || !ReferenceEquals(Focus(), headings[0]))
            {
                _smoke!.Error($"{page.Id}: opened, the focus is on {Focus()} and not on the title");
                continue;
            }
            // The headings of the rows a list has not built yet count too: a list builds only the rows in view.
            var inRows = Descendants<ItemsControl>((FrameworkElement)window.GetService(page.View)!).Where(l => l.IsVisible && Headings.GetInRows(l)).SelectMany(l => l.Items.Cast<object>())
                .Select(row => row switch { AppRow r => r.GroupHeader, TweakGroupRow r => r.Title, PowerGroupRow r => r.Name, StartGroup r => r.Name, _ => null }).OfType<string>();
            var expected = headings.Select(h => h.Text).Concat(inRows).Distinct().ToList();
            var reached = new List<string> { headings[0].Text };
            for (var from = Focus(); ; from = Focus())
            {
                window.GoToSection(1);
                // In a table the row of the group takes the focus for its heading.
                var heading = Focus() switch { System.Windows.Controls.TextBlock text => text.Text, TableRow row => Headings.First(row)?.Text, _ => null };
                if (ReferenceEquals(Focus(), from) || heading is null || reached.Count > 500) break;
                reached.Add(heading);
            }
            if (expected.Except(reached).ToList() is { Count: > 0 } missed) _smoke!.Error($"{page.Id}: Ctrl+Down did not come to \"{string.Join("\", \"", missed)}\"");
        }
        vm.CurrentPage = Page.Overview;
        vm.SelectedItem = vm.Findings.FirstOrDefault();
        vm.ShowResult("...");
        await Settled();
        var parts = new List<MainWindow.WindowPart?>();
        for (var i = 0; i < 5; i++)
        {
            window.GoToPart(1);
            parts.Add(window.PartOf(System.Windows.Input.FocusManager.GetFocusedElement(window) as DependencyObject));
        }
        if (parts.Distinct().Count() != 5 || parts.Contains(null)) _smoke!.Error($"F6 went to {string.Join(", ", parts)}");
        vm.ResultOpen = false;
        vm.SelectedItem = null;
    }

    /// <summary>The navigation pane is too low for all pages there: the open one is in view, and the wheel reaches the others.</summary>
    private async Task SmokeLowWindowAsync(MainViewModel vm, MainWindow window)
    {
        var (width, height, size) = (window.Width, window.Height, Services.TextScale.Factor);
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        Services.TextScale.Set(1.5);
        await Settled();
        if (NavScroll.Pane(window.Nav) is not { ScrollableHeight: > 0 } pane) _smoke!.Error("the navigation pane does not scroll in the lowest window");
        else
        {
            var open = window.Nav.IsPaneOpen;
            foreach (var withNames in new[] { false, true })
            {
                // Opened by hand: the window folds it by itself at this size.
                window.Nav.IsPaneOpen = withNames;
                await Settled();
                if (window.Nav.IsPaneOpen != withNames) _smoke!.Error("the navigation does not stay as it was set");
                foreach (var page in PageRegistry.All)
                {
                    vm.CurrentPage = page.Id;
                    await Settled();
                    if (window.OpenPlaceItem() is not { } item || !NavScroll.Shows(pane, item)) _smoke!.Error($"{page.Id}: its item in the navigation is out of view, pane open: {withNames}");
                }
            }
            window.Nav.IsPaneOpen = open;
            pane.ScrollToTop();
            await Settled();
            ((UIElement)pane.Content).RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, -System.Windows.Input.Mouse.MouseWheelDeltaForOneLine) { RoutedEvent = UIElement.MouseWheelEvent });
            await Settled();
            if (pane.VerticalOffset <= 0) _smoke!.Error("the mouse wheel does not scroll the navigation");
        }
        Services.TextScale.Set(size);
        (window.Width, window.Height) = (width, height);
        await Settled();
    }

    /// <summary>Every dialog, shown without waiting for an answer and closed again.</summary>
    private async Task SmokeDialogsAsync(MainViewModel vm, MainWindow window, AppServices services)
    {
        Task Show(string name, Func<Task<Window>> build, Func<Window, Task>? then = null) => StepAsync($"dialog {name}", async () =>
        {
            var dialog = await build();
            dialog.Owner = window;
            KeepOffScreen(dialog);
            dialog.Show();
            await Settled();
            if (then is not null)
            {
                await then(dialog);
                await Settled();
            }
            if (dialog is ConfirmWindow confirm && await ShowValuesAsync(confirm)) await Settled();
            if (dialog.Content is FrameworkElement content) Hear(content, "dialog", firstLevel: 2);
            await ScrollToTheEndAsync(dialog);
            dialog.Close();
            await Settled();
        });
        Task<ConfirmRequest> RequestAsync(TweakDefinition t) => vm.Runner.RequestAsync(t, new ApplyOptions(), vm.Facts);

        // One change of each kind the confirmation words differently.
        var tweaks = services.Catalog.Visible.DistinctBy(t => (t.EffectiveRisk, t.AntiCheatSensitive, t.Reversibility, t.Preview, t.IsBootCritical, t.TakesMinutes)).ToList();
        var defaults = services.Catalog.Visible.Select(WindowsDefaults.Build).OfType<TweakDefinition>().Take(1);
        foreach (var t in tweaks.Concat(defaults)) await Show($"confirm {t.Id}", async () => new ConfirmWindow(await RequestAsync(t)));
        await Show($"values of {tweaks[0].Id}", async () => new ConfirmWindow(await RequestAsync(tweaks[0]) with { IsUndo = true, ViewOnly = true, Sheet = null }));
        await Show("confirm a batch", async () => new ConfirmWindow(await vm.Runner.BatchRequestAsync(services.Catalog.Visible.Where(t => t.IsBatchSafe).Take(12).ToList(),
            Loc.Instance["Rec_Title"], Loc.Instance["Rec_Intro"])));
        // The window of a change in each of its states, for one change and for several.
        foreach (var some in new[] { tweaks.Take(1).ToList(), tweaks.Take(6).ToList() })
            foreach (var state in SheetStates)
                await Show($"{state} of {some.Count}", async () => new ConfirmWindow(await SheetRequestAsync(state, some, vm)),
                    dialog => ShowSheetStateAsync(state, (ConfirmWindow)dialog, ((ConfirmWindow)dialog).Sheet!));
        // Only with --media-demo: without a catalog the choices make no whole request.
        if (vm.InstallMedia.ReviewRequest() is { } review) await Show("review of the install media", () => Task.FromResult<Window>(new ConfirmWindow(review)));
        foreach (var (name, build) in MessageDialogs()) await Show($"message {name}", () => Task.FromResult<Window>(build()));
        foreach (var (name, build) in ImportDialogs(services, vm.Facts, vm.ExpertMode)) await Show($"import {name}", () => Task.FromResult<Window>(build()));
        await Show("changes no longer in place", async () =>
        {
            vm.PreviewDrift("on");
            return new ConfirmWindow(await vm.ResetRequestAsync());
        });
        await Show("licenses", () => Task.FromResult<Window>(new LicensesWindow(_ => { })));
        foreach (var form in Enum.GetValues<ReportForm>()) await Show($"report {form}", async () => new ReportWindow(await vm.ReportAsync(form)));
        foreach (var reg in new[] { false, true })
            await Show($"script {(reg ? "reg" : "powershell")}", async () => new ScriptWindow(new ScriptViewModel(await Task.Run(() => SampleScript(vm)), "script", new Dialogs(), DateTime.Now) { IsReg = reg }));
    }

    /// <summary>What shows only now and then: the setup screen, a new version, changes no longer in place, the progress banner, Select mode, a small window.</summary>
    private async Task SmokeNoticesAsync(MainViewModel vm, MainWindow window)
    {
        await StepAsync("install offer", async () =>
        {
            vm.PreviewInstallOffer(portable: true);
            await Settled();
            vm.PreviewInstallOffer(portable: false);
            vm.InstallOffered = false;
        });
        await StepAsync("setup screen", async () =>
        {
            vm.CurrentPage = Page.Settings;
            vm.CanInstall = true;
            vm.SetupShown = true;
            await Settled();
            vm.SetupShown = false;
        });
        foreach (var state in new[] { "on", "search", "restart", "cutoff", "found", "failed", "interrupted", "finish", "left" })
            await StepAsync($"changes demo {state}", async () =>
            {
                vm.PreviewChanges(state);
                vm.CurrentPage = Page.Changes;
                for (var tab = 0; tab < ChangesViewModel.TabCount; tab++)
                {
                    vm.ChangesTab = tab;
                    await SmokeViewAsync(window, PageRegistry.Of(Page.Changes));
                }
                vm.Changes.Problem = vm.Changes.Symptoms[1];
                await Settled();
                vm.Changes.Problem = vm.Changes.Symptoms[0];
            });
        foreach (var state in new[] { "done", "restart", "ineffect", "since", "update", "news", "goal" })
            await StepAsync($"overview demo {state}", async () =>
            {
                vm.CurrentPage = Page.Overview;
                vm.PreviewOverview(state);
                await SmokeViewAsync(window, PageRegistry.Of(Page.Overview));
            });
        vm.CancelGoalCommand.Execute(null);
        foreach (var chip in vm.CheckFilter.All.Where(c => c.IsShown))
            await StepAsync($"overview only {chip.Key}", async () =>
            {
                vm.CheckFilter.Selected = chip;
                await SmokeViewAsync(window, PageRegistry.Of(Page.Overview));
            });
        // The row that opens in its place, and the longer list.
        foreach (var row in vm.Todos.Where(t => t.IsSettings).ToList())
            await StepAsync("overview settings open", async () =>
            {
                vm.OpenTodoCommand.Execute(row);
                await SmokeViewAsync(window, PageRegistry.Of(Page.Overview));
            });
        await StepAsync("notices", async () =>
        {
            vm.CurrentPage = Page.Overview;
            vm.PreviewUpdateFound(new Version(99, 0, 0));
            foreach (var state in new[] { "one", "setback", "on" })
            {
                vm.PreviewDrift(state);
                await Settled();
            }
            vm.ShowResult(Loc.Instance["Result_NothingToDo"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
            await Settled();
            vm.ResultOpen = false;
        });
        await StepAsync("progress banner", async () =>
        {
            using var stop = new CancellationTokenSource();
            using var work = vm.Runner.Work.Begin(Loc.Instance["Work_Apply"], stop, duration: Durations.Servicing);
            work.Step(2, 12, "2");
            await Settled();
        });
        await StepAsync("every view of the tweaks, sorted and with everything ticked", async () =>
        {
            vm.CurrentPage = Page.Tweaks;
            foreach (var view in Enum.GetValues<TweakView>())
            {
                vm.TweakViewMode = view;
                await Settled();
            }
            vm.TweakViewMode = TweakView.All;
            vm.TweakSort.By("impact", largestFirst: true);
            vm.PickAllTweaksCommand.Execute(null);
            await Settled();
            vm.ClearTweakPicksCommand.Execute(null);
            vm.TweakSort.Clear();
        });
        var (width, height) = (window.Width, window.Height);
        await StepAsync("smallest window with details", async () =>
        {
            (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
            vm.SelectedItem = vm.Tweaks.FirstOrDefault();
            await Settled();
            vm.SelectedItem = null;
        });
        (window.Width, window.Height) = (width, height);
        await Settled();
    }
}
