using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Logging;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;
using Wpf.Ui.Appearance;

namespace Optimizer.App;

/// <summary>
/// The developer switches of the window (--screenshot and the switches that go with it, --perf, --tab-order, --report;
/// --smoke is in App.Smoke.cs): they only read and render, and write their output to a file the caller names
/// (<see cref="OutputFile"/>).
/// </summary>
public partial class App
{
    /// <summary>Developer aid (--screenshot and the switches that go with it): renders the window and dialogs to PNG files.</summary>
    private async Task SaveScreenshotsAsync(CliArgs args, MainViewModel vm, MainWindow window, AppServices services, string shot)
    {
        // A place by its name in the code, or a page; "Apps", "Startup" and others are both, and the page counts: its tabs are the ones --page-tab means.
        if (PageRegistry.Named(args.Value("--page")) is { } page) vm.CurrentPage = page.Id;
        else if (PlaceRegistry.Named(args.Value("--page")) is { } place) vm.OpenPlace(place.Id);
        // The install media page with --media-demo reads its sample catalog on opening: the picture shows it read.
        if (vm.CurrentPage == Page.InstallMedia) await vm.InstallMedia.EnsureLoadedAsync();
        // Developer aid (VM test): the page with this own ISO read, its editions and the apps of the chosen one (attached read-only).
        if (args.Value("--media-iso") is { } mediaIso)
        {
            vm.InstallMedia.ExpandOptions = true;
            vm.InstallMedia.UseDownload = false;
            vm.InstallMedia.IsoPath = mediaIso;
            await vm.InstallMedia.IsoLoading;
            await vm.InstallMedia.AppsLoading;
        }
        if (args.Value("--pane") is "closed") window.Nav.IsPaneOpen = false;
        // The tab of a page with tabs, counted from 0.
        if (int.TryParse(args.Value("--page-tab"), CultureInfo.InvariantCulture, out var pageTab))
        {
            // Startup keeps the numbers it had while the tasks and the services were tabs of it.
            if (vm.CurrentPage == Page.Startup) (vm.CurrentPage, pageTab) = StartupTabAt(pageTab);
            if (PageRegistry.Of(vm.CurrentPage).Tabs is { } tabs) tabs.Set(vm, Math.Clamp(pageTab, 0, tabs.Count - 1));
        }
        // Pixels per layout pixel in the PNG files of this run (1 to 3): 2 gives sharp text where a page shows the
        // picture smaller or on a high-density screen. The window and its layout keep their size.
        if (double.TryParse(args.Value("--shot-scale"), CultureInfo.InvariantCulture, out var shotScale)) _shotScale = Math.Clamp(shotScale, 1, 3);
        if (double.TryParse(args.Value("--width"), CultureInfo.InvariantCulture, out var width)) window.Width = Math.Max(window.MinWidth, width);
        if (double.TryParse(args.Value("--height"), CultureInfo.InvariantCulture, out var height)) window.Height = Math.Max(window.MinHeight, height);
        if (args.Value("--select") is { } id)
            vm.SelectedItem = vm.Findings.Append(vm.GameAccess).FirstOrDefault(i => i?.Finding.Id == id) ?? vm.PassedResult(id);
        // The details at the steps, as the row's "Show steps" opens them.
        if (args.Has("--steps") && vm.SelectedItem is FindingItemViewModel result) vm.ShowSteps(result);
        if (args.Value("--symptom") is { } symptom) vm.OpenSymptoms(symptom);
        if (args.Value("--preview-drift") is { } drift) vm.PreviewDrift(drift);
        if (args.Value("--overview-demo") is { } overview) vm.PreviewOverview(overview);
        if (Enum.TryParse<CheckResult>(args.Value("--results"), ignoreCase: true, out var only)) vm.ShowChecks(only);
        if (args.Value("--changes-demo") is { } changes) vm.PreviewChanges(changes);
        if (Version.TryParse(args.Value("--update-shot"), out var newer)) vm.PreviewUpdateFound(newer);
        // The offer to install on the Overview (offer; stick: for a copy on a USB stick), the setup screen, or (card) Settings'
        // Install entry, none of which the Debug exe would show (not elevated, not signed).
        if (args.Value("--setup-shot") is { } setupShot)
        {
            if (setupShot is "offer" or "stick") vm.PreviewInstallOffer(portable: setupShot == "stick");
            vm.CanInstall = true;
            vm.SetupShown = setupShot is not ("card" or "offer" or "stick");
        }
        if (Enum.TryParse<TweakView>(args.Value("--tweak-view"), ignoreCase: true, out var tweakView)) vm.TweakViewMode = tweakView;
        // Developer aid: the filters open with these check boxes ticked (their keys, comma-separated; "open": none).
        if (args.Value("--tweak-filters") is { } tweakFilters)
        {
            vm.TweakFiltersOpen = true;
            foreach (var f in vm.TweakStateFilters.Concat(vm.TweakTagFilters).Where(f => tweakFilters.Split(',').Contains(f.Key))) f.IsOn = true;
        }
        // Developer aid: the table sorted by a column (name, impact, affects, risk, needs, state).
        if (args.Value("--tweak-sort") is { } column) vm.TweakSort.By(column, column is "impact" or "risk");
        // Developer aid: the search box of the lists on Tweaks, Startup and Services.
        if (args.Value("--list-search") is { } words)
        {
            vm.TweakSearch = words;
            foreach (var table in vm.Startup.Tables.Concat(vm.ServicesPage.Tables)) table.Search = words;
        }
        if (args.Value("--category") is { } cat) vm.OpenTweakGroup(cat);
        if (int.TryParse(args.Value("--impact"), CultureInfo.InvariantCulture, out var impact)) vm.TweakImpactMin = impact;
        // Developer aid: these tweaks ticked (comma-separated ids, or "all" as Ctrl+A), with the bar for them; nothing runs. The
        // rows of the place Startup are ticked once they are read (ShowStartRows).
        if (args.Value("--pick") is { } pick)
        {
            if (pick == "all") vm.PickAllTweaksCommand.Execute(null);
            else
                foreach (var row in vm.Tweaks.Where(t => pick.Split(',').Contains(t.Tweak.Id))) row.IsPicked = true;
        }
        // Developer aid: the progress banner as a batch shows it (third of twelve changes, with Stop); nothing runs. With
        // "slow": as SFC shows it, with a percentage, Stop and the note that it can take several minutes.
        if (args.Value("--work-demo") == "slow")
            vm.Runner.Work.Begin(Loc.Instance["Work_Sfc"], new CancellationTokenSource(), duration: Durations.Servicing).Report(42, null);
        else if (args.Has("--work-demo") && vm.Tweaks.FirstOrDefault() is { } demo)
            vm.Runner.Work.Begin(Loc.Instance["Work_Apply"], new CancellationTokenSource()).Step(2, 12, vm.Runner.ShownTitle(demo.Tweak));
        // Developer aid: the Storage page with a folder analyzed (read only), on the tab --storage-tab names (0 to 4).
        if (args.Value("--storage-scan") is { } storageFolder)
        {
            vm.CurrentPage = Page.Storage;
            await vm.Storage.EnsureLoadedAsync();
            await vm.Storage.AnalyzeFolderAsync(storageFolder);
            if (int.TryParse(args.Value("--storage-tab"), CultureInfo.InvariantCulture, out var storageTab)) vm.Storage.Tab = Math.Clamp(storageTab, 0, StorageViewModel.TabCount - 1);
            // --storage-since C:\before: what grew, as if that folder were the earlier state of the one analyzed.
            if (args.Value("--storage-since") is { } storageBefore) await vm.Storage.CompareWithFolderAsync(storageBefore);
            // --storage-type mp4: opens that extension's group on the File types tab and selects it.
            if (args.Value("--storage-type") is { } storageType && vm.Storage.TypeGroups.FirstOrDefault(g => Optimizer.Core.Storage.FileTypes.GroupOf(storageType) == g.Group) is { } typeGroup)
            {
                typeGroup.IsExpanded = true;
                vm.Storage.SelectedType = typeGroup.Extensions.FirstOrDefault(t => t.Extension == storageType.TrimStart('.').ToLowerInvariant());
            }
            // The file lists add their rows once their path checks are made.
            await vm.Storage.RowsBuilt;
            // --storage-select a.bin,docs: selects entries by name on the open tab for the command bar (Folders: the
            // first match; the file lists: every match). Only selects; nothing is opened, copied or moved.
            if (args.Value("--storage-select") is { } storageSelect && vm.Storage.Tree is { } storageTree)
            {
                var names = storageSelect.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (vm.Storage.Tab == StorageViewModel.TabFolders)
                    vm.Storage.SelectedEntry = Enumerable.Range(1, storageTree.Count - 1).FirstOrDefault(i => !storageTree.IsRemoved(i) && names.Contains(storageTree.Name(i)), -1);
                else
                    foreach (var row in vm.Storage.TypeFiles.Concat(vm.Storage.LargestFiles).Concat(vm.Storage.Duplicates).Where(r => names.Contains(System.IO.Path.GetFileName(r.Path))))
                        row.Selected = true;
            }
        }
        await Task.Delay(1500); // pages that load their own data (startup, services, apps)
        // Install & update reads its drivers last, Startup and Services & tasks check signatures last: on a busy PC that
        // can take longer than that.
        for (var waited = 0; waited < 20_000 && vm.CurrentPage switch
             {
                 Page.Apps => vm.Apps.IsLoading,
                 Page.Startup => vm.Startup.IsLoading,
                 Page.Services => vm.ServicesPage.IsLoading,
                 _ => false,
             }; waited += 250)
            await Task.Delay(250);
        if (vm.CurrentPage is Page.Startup or Page.Services && vm.OpenStartTable is { } startTable) ShowStartRows(args, startTable);
        // Developer aid: the row of a game on the Games page open, by the start of its name ("first": the first one; "facts": the last row).
        if (args.Value("--open-game") is { } openGame)
        {
            if (openGame is "facts") foreach (var row in vm.Games.Rows.OfType<GameFeaturesRow>()) row.IsExpanded = true;
            else if (vm.Games.Games.FirstOrDefault(g => openGame is "first" || g.Name.StartsWith(openGame, StringComparison.OrdinalIgnoreCase)) is { } game) game.IsExpanded = true;
            await Task.Delay(800);
        }
        if (args.Value("--preview-uninstall") is "on")
        {
            vm.CurrentPage = Page.Debloat;
            vm.DebloatTab = 1;
            vm.Programs.PreviewUninstall();
        }
        // Developer aid: the benchmark's card on the Performance page with a finished comparison of a made-up game.
        if (args.Has("--bench-demo"))
        {
            await vm.Performance.Loading;
            vm.Performance.Benchmark.ShowDemo();
        }
        // Developer aid: one step of "Before and after" on the Games page with a made-up game; nothing is recorded or changed.
        if (args.Value("--trial-demo") is { } trial)
        {
            await vm.Performance.Loading;
            vm.Games.BeforeAfter?.ShowDemo(trial);
            await Task.Delay(800);
        }
        // Developer aid: "What limits my game" with the result of a made-up recording; nothing is recorded or saved.
        if (args.Has("--play-demo"))
        {
            await vm.Performance.Loading;
            vm.Performance.PlayCheck.ShowDemo();
        }
        // Developer aid: a finished "Slow right now" and the throttle checks' texts with made-up results; nothing is saved.
        if (args.Has("--measure-demo"))
        {
            await vm.Performance.Loading;
            await vm.Performance.ShowMeasureDemoAsync();
        }
        // Developer aid: a finished measurement of driver delays of a made-up PC; nothing is recorded. "row" also opens a driver.
        if (args.Value("--delays-demo") is { } delays)
        {
            await vm.Delays.EnsureLoadedAsync();
            vm.Delays.ShowDemo();
            if (delays == "row") vm.Delays.OpenCommand.Execute(vm.Delays.Rows[0]);
        }
        // Developer aid: two setups nobody saved on Windows tweaks, Setups; nothing is written.
        if (args.Has("--setups-demo"))
        {
            await vm.Setups.EnsureLoadedAsync();
            await vm.Setups.ShowDemoAsync();
        }
        // Developer aid: the details of one setting of the active power plan, by a part of its name; only read.
        if (args.Value("--power-setting") is { } setting)
        {
            await vm.PowerPlan.EnsureLoadedAsync();
            vm.PowerPlan.ShowSetting(setting);
        }
        // Developer aid: a finished connection check of a made-up network on Tools, tab Network, or network drives there;
        // nothing is asked or sent.
        if (args.Value("--connection-demo") is { } connection)
        {
            await vm.Network.EnsureLoadedAsync();
            if (connection == "drives") vm.Network.ShowDrivesDemo();
            else vm.Network.Connection.ShowDemo(connection);
        }
        // Developer aid: live sensor readings on the Performance page (read only); "all" also opens every full list.
        if (args.Value("--sensors") is "on" or "all")
        {
            // --activity-demo: fixed programs in the program lists and one demo drive card (reads and ends nothing).
            if (args.Has("--activity-demo")) vm.Performance.UseActivityDemo();
            vm.Performance.SensorsOn = true;
            for (var waited = 0; vm.Performance.SensorGroups.Count == 0 && waited < 15_000; waited += 250) await Task.Delay(250);
            await Task.Delay(2500); // the next read: some sensors report only from the second one
            if (args.Value("--sensors") is "all")
                foreach (var group in vm.Performance.SensorGroups) group.IsExpanded = true;
            // --select-program Steam: that program's details open, as after a click on its row.
            if (args.Value("--select-program") is { } program)
            {
                vm.Performance.SelectProgram(program);
                await Task.Delay(800);
            }
        }
        if (args.Value("--select") is { } tid && vm.Tweaks.FirstOrDefault(t => t.Tweak.Id == tid) is { } tweak)
        {
            vm.SelectedItem = tweak;
            // Its card in view: open the group it is in.
            if (vm.TweakRows.OfType<TweakGroupRow>().FirstOrDefault(g => g.Items.Contains(tweak)) is { } group) vm.OpenTweakGroup(group.Key);
        }
        // Developer aid: type into the search box (Ctrl+F) and show the results.
        if (args.Value("--search") is { } query)
        {
            vm.GlobalSearch = query;
            await Task.Delay(1500);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            // The results are a popup, outside the window's picture: saved next to it.
            if (window.SearchPopup.Child is FrameworkElement results)
                SaveVisual(results, window, System.IO.Path.ChangeExtension(shot, null) + "-search.png");
            // Closed again: an open popup keeps the mouse captured, and on a real desktop Windows moves it onto the screen
            vm.SearchResultsOpen = false;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        }
        // The inspector document is built in the background: wait for it before the picture.
        if (vm.SelectedItem is { } selected) await selected.MarkdownAsync();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        // Developer aid: switch the theme while the page is open, as Settings does (checks text that keeps old colors).
        if (args.Value("--switch-theme") is { } switchTo)
        {
            ApplyTheme(switchTo, save: false);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        }
        // Developer aid: show the bottom of long pages (Settings > About), or scroll down by a number of pixels.
        if (args.Value("--scroll") is { } scroll && (scroll == "end" || double.TryParse(scroll, CultureInfo.InvariantCulture, out _)))
        {
            foreach (var sv in Descendants<System.Windows.Controls.ScrollViewer>(window))
                if (scroll == "end") sv.ScrollToEnd();
                else sv.ScrollToVerticalOffset(double.Parse(scroll, CultureInfo.InvariantCulture));
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        }
        await Task.Delay(400);
        SaveScreenshot(window, shot);
        if (args.Value("--tab-order") is { } tabFile) WriteTabOrder(window, tabFile);
        // Developer aid: the More options menu of the first row that has one (Startup, Services), or with "header"
        // the menu of the page header's drop-down button (Startup's More), saved next to the picture (a popup).
        (System.Windows.Controls.Button Button, System.Windows.Controls.ContextMenu Menu)? options = !args.Has("--more-options") ? null
            : args.Value("--more-options") == "header"
                ? Descendants<Wpf.Ui.Controls.DropDownButton>(window).FirstOrDefault(b => b.IsVisible && b.Flyout is System.Windows.Controls.ContextMenu) is { Flyout: System.Windows.Controls.ContextMenu flyout } dropDown
                    ? (dropDown, flyout)
                    : null
                // A menu of these rows is made when it opens.
                : Descendants<Wpf.Ui.Controls.Button>(window).FirstOrDefault(b => b is { DataContext: StartLine, IsVisible: true }) is { DataContext: StartLine line } rowButton
                    ? (rowButton, StartMenu.Of(line, simple: !vm.FullView))
                    : null;
        if (options is var (more, menu))
        {
            menu.PlacementTarget = more;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
            await Task.Delay(600); // the menu's opening animation
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            // The popup's root: the menu with its border and shadow, as large as it opened.
            DependencyObject top = menu;
            while (VisualTreeHelper.GetParent(top) is { } parent) top = parent;
            SaveVisual(top as FrameworkElement ?? menu, window, System.IO.Path.ChangeExtension(shot, null) + "-menu.png");
            menu.IsOpen = false;
        }

        // The dialogs below as on a screen with this much room above the taskbar (672: 1920 x 1080 at 150 %).
        if (double.TryParse(args.Value("--work-area"), CultureInfo.InvariantCulture, out var workArea)) ScreenWorkArea.HeightForShots = workArea;
        // Developer aid: render the confirmation dialog of a tweak, or of several as one batch, without applying anything.
        var confirmed = (args.Value("--confirm") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(c => services.Catalog.Get(c) ?? FeatureTweak(c) ?? DefaultChange(services, c)).OfType<Optimizer.Core.Tweaks.TweakDefinition>().ToList();
        if (confirmed.Count > 0 && args.Value("--confirm-shot") is { } confirmShot)
        {
            var dlg = new ConfirmWindow(await SheetRequestAsync("question", confirmed, vm)) { Owner = window };
            KeepOffScreen(dlg);
            dlg.Show();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(400);
            SaveScreenshot(dlg, confirmShot);
            // The simple view: once more with the exact values.
            if (await ShowValuesAsync(dlg)) SaveScreenshot(dlg, System.IO.Path.ChangeExtension(confirmShot, null) + "-values.png");
            if (args.Value("--tab-order") is { } confirmTabs) WriteTabOrder(dlg, System.IO.Path.ChangeExtension(confirmTabs, null) + "-confirm.txt");
            dlg.Close();
            // The same window further on, or the way back: with results made up for it, nothing is applied.
            foreach (var state in SheetStates.Intersect((args.Value("--confirm-as") ?? "").Split(',', StringSplitOptions.TrimEntries)))
            {
                var file = System.IO.Path.ChangeExtension(confirmShot, null) + "-" + state;
                var asked = await SheetRequestAsync(state, confirmed, vm);
                var later = new ConfirmWindow(asked) { Owner = window };
                KeepOffScreen(later);
                later.Show();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await ShowSheetStateAsync(state, later, asked.Sheet!);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(400);
                SaveScreenshot(later, file + ".png");
                if (await ShowValuesAsync(later)) SaveScreenshot(later, file + "-values.png");
                if (args.Value("--tab-order") is { } stateTabs) WriteTabOrder(later, System.IO.Path.ChangeExtension(stateTabs, null) + $"-confirm-{state}.txt");
                later.Close();
            }
        }

        // Developer aid: with --media-demo review, the review before the install media build (nothing is built).
        if (args.Value("--media-demo") is { } demoShows && demoShows.Split(',', StringSplitOptions.TrimEntries).Contains("review")
            && args.Value("--confirm-shot") is { } reviewShot && vm.InstallMedia.ReviewRequest() is { } review)
        {
            var dlg = new ConfirmWindow(review) { Owner = window };
            KeepOffScreen(dlg);
            dlg.Show();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(400);
            SaveScreenshot(dlg, reviewShot);
            dlg.Close();
        }

        // Developer aid: render the question dialog with two buttons (update), with three (restore point, System Protection
        // off), the restore point question with System Protection on, the uninstall question with active changes
        // and the PawnIO driver and without either, and the Expert mode question.
        if (args.Value("--message-shot") is { } messageShot)
        {
            foreach (var (name, build) in MessageDialogs())
            {
                var file = name == "update" ? messageShot : $"{System.IO.Path.ChangeExtension(messageShot, null)}-{name}.png";
                var dlg = build();
                dlg.Owner = window;
                KeepOffScreen(dlg);
                dlg.Show();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(400);
                SaveScreenshot(dlg, file);
                dlg.Close();
            }
        }

        // Developer aid: the small window of the first second (it is drawn without WPF, so the page pictures cannot show it).
        if (args.Value("--splash-shot") is { } splashShot) SaveSplash(splashShot, VisualTreeHelper.GetDpi(window).DpiScaleX * _shotScale);

        // Developer aid: render the check list of an import with a sample file, and the one of a file with nothing left to do.
        if (args.Value("--import-shot") is { } importShot)
        {
            foreach (var (name, build) in ImportDialogs(services, vm.Facts, vm.ExpertMode))
            {
                var dlg = build();
                dlg.Owner = window;
                KeepOffScreen(dlg);
                dlg.Show();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(400);
                SaveScreenshot(dlg, name == "sample" ? importShot : $"{System.IO.Path.ChangeExtension(importShot, null)}-{name}.png");
                dlg.Close();
            }
        }

        // Developer aid: with --preview-drift, the list where each change that is no longer in place has its check box.
        if (args.Value("--drift-shot") is { } driftShot)
        {
            var dlg = new ConfirmWindow(await vm.ResetRequestAsync()) { Owner = window };
            KeepOffScreen(dlg);
            dlg.Show();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(400);
            SaveScreenshot(dlg, driftShot);
            if (await ShowValuesAsync(dlg)) SaveScreenshot(dlg, System.IO.Path.ChangeExtension(driftShot, null) + "-values.png");
            if (args.Value("--tab-order") is { } driftTabs) WriteTabOrder(dlg, System.IO.Path.ChangeExtension(driftTabs, null) + "-list.txt");
            dlg.Close();
        }

        // Developer aid: render the Licenses window (Settings > About).
        if (args.Value("--licenses-shot") is { } licensesShot)
        {
            var lic = new LicensesWindow(_ => { }) { Owner = window };
            KeepOffScreen(lic);
            lic.Show();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(400);
            SaveScreenshot(lic, licensesShot);
            lic.Close();
        }

        // Developer aid: the script window with everything --changes-demo or this PC has, as both kinds of file and as the undo.
        if (args.Value("--script-shot") is { } scriptShot)
        {
            foreach (var (name, reg, undo) in new[] { ("powershell", false, false), ("reg", true, false), ("undo", false, true) })
            {
                var dlg = new ScriptWindow(new ScriptViewModel(SampleScript(vm), Loc.Instance.Format("ScriptWindow_TitleMany", 4), new Dialogs(), DateTime.Now) { IsReg = reg, IsUndo = undo }) { Owner = window };
                KeepOffScreen(dlg);
                dlg.Show();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(400);
                SaveScreenshot(dlg, $"{System.IO.Path.ChangeExtension(scriptShot, null)}-{name}.png");
                dlg.Close();
            }
        }

        // Developer aid: the report window in every form, and the picture to share as the file it becomes. With --bench-demo
        // the made-up game's benchmark is in it.
        if (args.Value("--report-shot") is { } reportShot)
        {
            var benchmark = args.Has("--bench-demo") ? vm.Performance.Benchmark.Shown : null;
            foreach (var form in Enum.GetValues<ReportForm>())
            {
                var file = $"{System.IO.Path.ChangeExtension(reportShot, null)}-{form}".ToLowerInvariant();
                var report = await vm.ReportAsync(form, benchmark);
                var dlg = new ReportWindow(report) { Owner = window };
                KeepOffScreen(dlg);
                dlg.Show();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(400);
                SaveScreenshot(dlg, file + ".png");
                dlg.Close();
                if (form is ReportForm.Picture or ReportForm.WebPage) SafeDelete.WriteReplacing($"{file}-file{report.Extension}", await report.FileContentAsync());
            }
        }
    }

    /// <summary>Four changes for --script-shot and --smoke, read from this PC and never run: one of them no .reg file can hold.</summary>
    private static Optimizer.Core.Tweaks.ScriptSet SampleScript(MainViewModel vm) => vm.Services.Engine.ScriptsFor(
        new[] { "explorer.fileExtensions", "explorer.classicContextMenu", "updates.featureUpdatesDeferred", "power.gamingPlan" }
            .Select(Optimizer.Core.Tweaks.TweakCatalog.Current.Get).OfType<Optimizer.Core.Tweaks.TweakDefinition>());

    /// <summary>Every question dialog by the name --message-shot gives its file, for that switch and --smoke; "update" is the plain one.</summary>
    private static IEnumerable<(string Name, Func<MessageWindow> Build)> MessageDialogs()
    {
        var version = AppInfo.Version.ToString(3);
        yield return ("update", () => new MessageWindow(Loc.Instance.Format("Update_ConfirmTitle", version), Loc.Instance.Format("Update_ConfirmText", version),
            Loc.Instance["Confirm_Cancel"], Loc.Instance["Update_Restart"]).WithLink(new(Loc.Instance.Format("News_Update", version), () => { })));
        yield return ("3", () => Dialogs.RestorePointDialog(protectionOn: false));
        yield return ("restorepoint", () => Dialogs.RestorePointDialog(protectionOn: true));
        yield return ("uninstall", () => Dialogs.UninstallDialog(new(3, 11, 1)
        {
            Accounts = [new("S-1-5-21-1-1-1-1002", @"PC\Anna", 9), new("S-1-5-21-1-1-1-1003", null, 2)],
            UnreadableFiles = [new(@"C:\power.fastStartupOff.json.damaged", "")],
        }, DataPaths.Root, pawnIoInstalled: true));
        yield return ("uninstall-0", () => Dialogs.UninstallDialog(new(0), DataPaths.Root, pawnIoInstalled: false));
        yield return ("expert", Dialogs.ExpertDialog);
        yield return ("name", () => Dialogs.NameDialog(new(Loc.Instance["Setups_SaveTitle"], Loc.Instance.Format("Setups_SaveText", 8), Loc.Instance["Setups_NameLabel"],
            Optimizer.Core.Setups.StarterSetup.All[0].NameIn(Loc.Instance.Language), Loc.Instance["Common_Save"], _ => new(true, Loc.Instance["Setups_NameReplaces"]))));
        foreach (var (name, build, release) in new[] { ("windows10", 19045, "22H2"), ("windows11", 22631, "23H2") })
        {
            var os = new BuildInfo(build, 1, release, "Core", "Windows 10 Home", CpuArchitecture.X64, false, null);
            yield return (name, () => GateDialog(OsGateNotice.For(OsGateResult.BlockedTooOld, os)));
        }
    }

    /// <summary>The import's check list for --import-shot and --smoke: a sample file with every kind of entry, and one that is all in place. Nothing is applied.</summary>
    private static IEnumerable<(string Name, Func<ImportWindow> Build)> ImportDialogs(AppServices services, Optimizer.Core.Tweaks.Facts facts, bool expertMode)
    {
        var catalog = CatalogData.Current;
        var fitting = services.Catalog.Tweaks.Where(t => !t.Hidden && Optimizer.Core.Tweaks.TweakEngine.AppliesTo(t, facts)).ToList();
        var together = fitting.Where(t => t.IsBatchSafe).Take(9).Select(t => t.Id).ToList();
        var own = fitting.Where(t => !t.IsBatchSafe).DistinctBy(t => (t.Preview, t.EffectiveRisk, t.AntiCheatSensitive)).Take(4).Select(t => t.Id).ToList();
        var elsewhere = services.Catalog.Tweaks.Where(t => !t.Hidden && !Optimizer.Core.Tweaks.TweakEngine.AppliesTo(t, facts)).Take(2).Select(t => t.Id);
        ImportChecklist Of(IReadOnlySet<string> applied, IReadOnlyList<string> tweaks, IReadOnlyList<string>? existing, IReadOnlyList<string>? installed)
        {
            var file = new Optimizer.Core.Backup.TransferFile(Optimizer.Core.Backup.ChangeTransfer.FileKind, Optimizer.Core.Backup.ChangeTransfer.CurrentFormat, "", "", new DateTimeOffset(2026, 12, 20, 18, 0, 0, TimeSpan.Zero), tweaks, [])
                { Existing = existing, Installed = installed, Profile = installed is null ? null : "office" };
            var targets = new Optimizer.Core.Backup.TransferTargets(null, null, null)
                { AppList = catalog.Apps, InstalledIds = new HashSet<string>(["7zip.7zip"], StringComparer.OrdinalIgnoreCase), Profiles = catalog.Profiles, CurrentProfile = "gaming" };
            return new ImportChecklist(Optimizer.Core.Backup.ChangeTransfer.Plan(file, services.Catalog, facts, applied, targets), file.Created, expertMode);
        }
        yield return ("sample", () => new ImportWindow(Of(new HashSet<string>(together.Take(2)), [.. together.Take(6), .. own, .. elsewhere, "sample.fromANewerVersion"], together.Skip(6).ToList(),
            ["Mozilla.Firefox", "Valve.Steam", "7zip.7zip", "Contoso.Tool"])));
        yield return ("empty", () => new ImportWindow(Of(new HashSet<string>(together), together, null, null)));
    }

    /// <summary>How long drivers hold up the processors, as text in English, with what the trace delivered (developer aid).</summary>
    private static async Task<int> WriteDriverDelaysAsync(string seconds, string path)
    {
        try
        {
            // First, so that a file that cannot be written does not cost the measurement.
            using var file = OutputFile(path);
            using var writer = new StreamWriter(file, new UTF8Encoding(false));
            try
            {
                var duration = TimeSpan.FromSeconds(int.Parse(seconds, NumberStyles.None, CultureInfo.InvariantCulture));
                var (result, details) = await DriverDelayMeasurement.RunWithDetailsAsync(duration);
                writer.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{result.Verdict}: {result.Run.Measured.TotalSeconds:0.0} s, {result.Run.Processors} processors, {result.Calls} calls\n"));
                writer.WriteLine(DriverDelayText.Report(result, "en"));
                writer.Write(details);
                return 0;
            }
            catch (DriverDelayException ex)
            {
                writer.WriteLine($"{ex.Failure}: {DriverDelayText.Failure(ex.Failure, "en")}");
                return 1;
            }
        }
        catch (Exception ex)
        {
            Log.Error("app", "driver delays not measured", ex);
            return 1;
        }
    }

    /// <summary>Headless scan -> Markdown report (developer aid for checking detection on real hardware).</summary>
    private static async Task<int> WriteReportAsync(string path, string lang, AppServices services, AppSettings settings)
    {
        try
        {
            var catalog = CatalogData.Current;
            // The window's scan pipeline, waiting for the background CPU sample (no tweak detection follows here).
            var (profile, findings, _) = await new ScanService(catalog, services.Context.Registry, services.BcdValues,
                leftovers: Optimizer.Core.Findings.Checks.LeftoverReads.From(services.Engine),
                ownChanges: () => Optimizer.Core.Stability.OwnChanges.Read(services.Store, services.Engine.Resolve),
                addedGames: () => Optimizer.Core.Hardware.AddedGames.ResolveAll(settings.AddedGames, catalog.Games)).RunAsync();
            var sb = new StringBuilder();
            sb.AppendLine($"# Tunero scan report ({DateTime.Now:yyyy-MM-dd HH:mm})").AppendLine();
            sb.AppendLine($"Readiness score: **{ReadinessScore.Compute(findings)}/100**, Windows {profile.Os.DisplayVersion} build {profile.Os.BuildString}, elevated: {profile.Elevation?.IsElevated}").AppendLine();
            foreach (var f in findings)
            {
                var item = new FindingItemViewModel(f, lang);
                sb.AppendLine($"## [{f.Status}] impact {f.Impact?.ToString() ?? "n/a"}/5: {item.Title}").AppendLine();
                sb.AppendLine(DocStore.Get(f.Id, lang) is { } page ? DocStore.RenderFinding(page, f.ForReport(), Labels.Current).Replace("\n## ", "\n### ") : "(no page)");
            }
            sb.AppendLine("## System info").AppendLine();
            sb.Append(HardwareReport.ToText(HardwareReport.Build(profile, Loc.Instance), bullet: "- "));
            using (var file = OutputFile(path))
            using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
                writer.Write(sb.ToString());
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error("app", "report failed", ex);
            return 1;
        }
    }

    private async Task WritePerfReportAsync(MainViewModel vm, string path)
    {
        var lines = new List<string>();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Mark("idle after the first scan");
        // The start, counted from the launch the user saw: the published exe starts itself once more for its protected
        // runtime folder, and the first process hands its start time to the second.
        DateTime processStart;
        using (var self = System.Diagnostics.Process.GetCurrentProcess()) processStart = self.StartTime;
        var launch = LaunchTime();
        if (Program.Splash?.ShownAt is { } splash) _startMarks.Add(("splash shown", splash));
        lines.Add(launch == processStart ? "start (ms after the process started)" : $"start (ms after the launch; this process started {(processStart - launch).TotalMilliseconds:0} ms after it)");
        foreach (var (name, at) in _startMarks.OrderBy(m => m.At)) lines.Add($"{at:HH:mm:ss.fff} {(at - launch).TotalMilliseconds,6:0} ms  {name}");
        // What the scan spent its time on: the probe times and every tool it started, from the session log.
        lines.AddRange(["", "scan steps and tools (session log)"]);
        foreach (var entry in Log.Snapshot(Log.MaxEntries).Where(e => e.Source is "scan" or "command" or "page"))
        {
            var ms = entry.Data is { } data && System.Text.RegularExpressions.Regex.Match(data, @"""ms"":(\d+)") is { Success: true } m ? m.Groups[1].Value : "";
            lines.Add($"{entry.Time:HH:mm:ss.fff} {ms,6} ms  {entry.Source}: {(entry.Message.Length > 110 ? entry.Message[..110] : entry.Message)}");
        }
        lines.AddRange(["", "interactions (until the UI is idle)"]);

        async Task Measure(string name, Action action, Func<Task>? settled = null)
        {
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            action();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var idle = watch.ElapsedMilliseconds;
            if (settled is null)
            {
                lines.Add($"{idle,6} ms  {name}");
                return;
            }
            // Work that goes on in the background after the UI is idle again (pages that read their data again).
            await settled();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            lines.Add($"{idle,6} ms  {name} (done after {watch.ElapsedMilliseconds} ms)");
        }
        Task PagesLoaded() => Task.WhenAll(vm.Pages.Select(p => p.Loading));

        foreach (var page in Enum.GetValues<Page>()) await Measure($"open {page} (first time)", () => vm.CurrentPage = page);
        await Task.Delay(3000); // pages that load their own data finish in the background
        await PagesLoaded();
        // .NET compiles the busy methods again in the background after the first visits. Until that is over, the second
        // ones show how far it is and not what a page costs.
        for (var (i, was) = (0, 0L); i < 15; i++)
        {
            var compiled = System.Runtime.JitInfo.GetCompiledMethodCount();
            if (compiled - was < 20) break;
            was = compiled;
            await Task.Delay(1000);
        }
        foreach (var page in Enum.GetValues<Page>()) await Measure($"open {page} (again)", () => vm.CurrentPage = page);
        lines.Add($"rows: apps {vm.Apps.Apps.Count}, drivers {vm.Apps.Drivers.Count}, startup {vm.Startup.Programs.Rows.Count}, services {vm.ServicesPage.ServiceTable.Rows.Count}, tasks {vm.ServicesPage.TaskTable.Rows.Count}");
        vm.CurrentPage = Page.Tweaks;
        await Measure("Tweaks: rebuild after a scan", vm.Rebuild);
        await Measure("Tweaks: expand all groups", () => vm.OpenAllTweakGroupsCommand.Execute(null));
        await Measure("Tweaks: collapse all groups", () => vm.CloseAllTweakGroupsCommand.Execute(null));
        if (vm.TweakRows.OfType<TweakGroupRow>().MaxBy(g => g.Items.Count) is { } largest)
        {
            await Measure($"Tweaks: open group {largest.Key}", () => vm.ToggleTweakGroupCommand.Execute(largest));
            await Measure($"Tweaks: close group {largest.Key}", () => vm.ToggleTweakGroupCommand.Execute(largest));
        }
        await Measure("Tweaks: only recommended on", () => vm.TweakViewMode = TweakView.Recommended);
        await Measure("Tweaks: only recommended off", () => vm.TweakViewMode = TweakView.All);
        await Measure("Tweaks: sorted by impact", () => vm.TweakSort.By("impact", largestFirst: true));
        await Measure("Tweaks: back to the groups", vm.TweakSort.Clear);
        await Measure("Tweaks: everything ticked", () => vm.PickAllTweaksCommand.Execute(null));
        await Measure("Tweaks: nothing ticked", () => vm.ClearTweakPicksCommand.Execute(null));
        var start = vm.SelectedProfile;
        foreach (var option in vm.ProfileOptions.Where(o => o != start).Take(2).Append(start).OfType<ProfileOption>())
            await Measure($"Tweaks: profile {option.Id}", () => vm.SetProfileForSession(option));
        var expert = vm.ExpertMode;
        await Measure($"Tweaks: Expert mode {(expert ? "off" : "on")}", () => vm.SetExpertModeForSession(!expert));
        await Measure($"Tweaks: Expert mode {(expert ? "on" : "off")}", () => vm.SetExpertModeForSession(expert));
        // What follows every change: the quick rescan and the rows built again (the change itself is Windows' time).
        var rescanFrom = DateTime.Now;
        Task? rescan = null;
        await Measure("Tweaks: rescan after a change", () => rescan = vm.AfterChangeAsync(), () => rescan!);
        foreach (var entry in Log.Snapshot(Log.MaxEntries).Where(e => e.Time >= rescanFrom && e.Source is "scan" or "command"))
        {
            var ms = entry.Data is { } data && System.Text.RegularExpressions.Regex.Match(data, @"""ms"":(\d+)") is { Success: true } m ? m.Groups[1].Value : "";
            lines.Add($"           {ms,6} ms  rescan {entry.Source}: {(entry.Message.Length > 100 ? entry.Message[..100] : entry.Message)}");
        }
        vm.CurrentPage = Page.Overview;
        await Measure("Overview: show passed on", () => vm.ShowChecks(CheckResult.Passed));
        await Measure("Overview: show passed off", () => vm.ToggleChecksCommand.Execute(null));

        // What the open window costs while nobody touches it, on the Overview and on the page with the live readings.
        lines.AddRange(["", "processor time of the open window over 10 s, in % of one core (all threads / the window's own)"]);
        async Task Idle(string name)
        {
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var (all, own, watch) = (ProcessorTime.OfProcess(), ProcessorTime.OfThisThread(), System.Diagnostics.Stopwatch.StartNew());
            await Task.Delay(10_000);
            double Share(TimeSpan before, TimeSpan after) => (after - before) / watch.Elapsed * 100;
            lines.Add($"{Share(all, ProcessorTime.OfProcess()),6:0.0} / {Share(own, ProcessorTime.OfThisThread()):0.0}  {name}");
        }
        // The rescan above also reads the lists of other pages again, which is not what this measures.
        await PagesLoaded();
        await Task.Delay(3000);
        await Idle("Overview");
        vm.CurrentPage = Page.Performance;
        await Idle("Performance, live readings off");
        vm.Performance.SensorsOn = true;
        for (var i = 0; i < 60 && vm.Performance.SensorGroups.Count == 0; i++) await Task.Delay(500);
        await Idle($"Performance, live readings on ({vm.Performance.SensorGroups.Count} cards)");
        vm.Performance.SensorsOn = false;
        lines.AddRange(["", "interactions (until the UI is idle)"]);

        // Switches in Settings, on the Settings page as a user would; nothing is saved.
        vm.CurrentPage = Page.Settings;
        var language = Loc.Instance.Language;
        var other = language == "de" ? "en" : "de";
        await Measure($"Settings: language {other}", () => Loc.Instance.SetLanguage(other), PagesLoaded);
        await Measure($"Settings: language {language}", () => Loc.Instance.SetLanguage(language), PagesLoaded);
        var dark = ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Dark;
        await Measure($"Settings: theme {(dark ? "Light" : "Dark")}", () => ApplyTheme(dark ? "Light" : "Dark", save: false));
        await Measure($"Settings: theme {(dark ? "Dark" : "Light")}", () => ApplyTheme(dark ? "Dark" : "Light", save: false));
        vm.CurrentPage = Page.Tweaks;
        await Measure($"Tweaks: theme {(dark ? "Light" : "Dark")}", () => ApplyTheme(dark ? "Light" : "Dark", save: false));
        await Measure($"Tweaks: theme {(dark ? "Dark" : "Light")}", () => ApplyTheme(dark ? "Dark" : "Light", save: false));
        using (var file = OutputFile(path))
        using (var writer = new StreamWriter(file))
            foreach (var line in lines) writer.WriteLine(line);
    }

    /// <summary>
    /// The open table of the place Startup as it is asked for: with a filter (--list-filter running), sorted by a column
    /// (--list-sort Publisher), rows ticked (--pick with names, or "all" as Ctrl+A) and one with its details open (--select
    /// with its name). Nothing is changed.
    /// </summary>
    private static void ShowStartRows(CliArgs args, StartTable table)
    {
        if (args.Value("--list-filter") is { } filter && table.Chips.All.Any(c => c.Key == filter)) table.Chips.Key = filter;
        if (Enum.TryParse<StartColumn>(args.Value("--list-sort"), ignoreCase: true, out var column)) table.Sort.By(column.ToString(), column == StartColumn.Impact);
        if (args.Value("--pick") is { } pick)
        {
            if (pick == "all") table.PickAllCommand.Execute(null);
            else
                foreach (var line in table.Lines.Where(l => pick.Split(',').Contains(l.Name, StringComparer.CurrentCultureIgnoreCase))) line.IsPicked = true;
        }
        if (args.Value("--select") is { } name && table.Lines.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.CurrentCultureIgnoreCase)) is { } row) table.OpenCommand.Execute(row);
    }

    /// <summary>Where <c>--page Startup --page-tab n</c> leads: 0 programs, 1 tasks, 2 services, 3 drivers, 4 more places, 5 boot times.</summary>
    internal static (Page Page, int Tab) StartupTabAt(int tab) => tab switch
    {
        1 => (Page.Services, ServicesViewModel.TabTasks),
        2 => (Page.Services, ServicesViewModel.TabServices),
        3 => (Page.Startup, (int)StartupTab.Drivers),
        4 => (Page.Startup, (int)StartupTab.Advanced),
        >= 5 => (Page.Startup, (int)StartupTab.BootTimes),
        _ => (Page.Startup, (int)StartupTab.SignIn),
    };

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }

    /// <summary>
    /// Ends a developer run (--screenshot, --perf, --smoke), with exit code 1 also when an unhandled exception was only
    /// logged on the way: a run that reported success over an error bar hid a page that failed. Nobody can close its
    /// window below the screen, so a run that does not end after Shutdown (seen once: an elevated --search run on a real
    /// desktop kept running after both pictures) writes that to the log and ends the process after 10 seconds.
    /// </summary>
    private void EndDeveloperRun(int exitCode)
    {
        if (_unhandled.Count > 0) exitCode = 1;
        Shutdown(exitCode);
        new System.Threading.Thread(() =>
        {
            System.Threading.Thread.Sleep(TimeSpan.FromSeconds(10));
            Log.Warn("app", "developer run still running 10 s after shutdown, ended", new { exitCode });
            Environment.Exit(exitCode);
        }) { IsBackground = true, Name = "developer run end" }.Start();
    }

    /// <summary>
    /// --confirm with the id of a Windows feature switch (Tools > Windows features), such as feature.on.tftp or
    /// capability.off.media.windowsmediaplayer: those tweaks are built when the switch is used, not read from the catalog.
    /// </summary>
    private static Optimizer.Core.Tweaks.TweakDefinition? FeatureTweak(string id) =>
        CatalogData.Current.Features.Features
            .SelectMany(f => new[] { true, false }.Select(on => f.Capability
                ? Optimizer.Core.Tools.OptionalCapabilityAction.Tweak(f, on) : Optimizer.Core.Tools.OptionalFeatureAction.Tweak(f, on)))
            .FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>--confirm with default.&lt;tweak id&gt;: the "Set back to Windows default" change of that catalog tweak.</summary>
    private static Optimizer.Core.Tweaks.TweakDefinition? DefaultChange(AppServices services, string id) =>
        Optimizer.Core.Tweaks.WindowsDefaults.IsDefaultId(id) && services.Catalog.Get(id[Optimizer.Core.Tweaks.WindowsDefaults.Prefix.Length..]) is { } t
            ? Optimizer.Core.Tweaks.WindowsDefaults.Build(t) : null;

    /// <summary>
    /// Developer runs (--screenshot, --perf, --smoke) render from the visual tree, not from the screen: the window opens
    /// below the primary monitor (so it keeps that monitor's DPI), without focus or taskbar button. Dialogs need it too: Windows
    /// moves a window centered on an owner off the screen back onto it.
    /// </summary>
    private static void KeepOffScreen(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = 0;
        window.Top = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight + 100;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
    }

    /// <summary>
    /// Developer aid (--tab-order): goes through the window with Tab as a keyboard user does and writes every stop with
    /// the name and type a screen reader announces, so stops without a name and stops that do nothing show up without
    /// Narrator. The window stays inactive: WPF moves the logical focus, which is where Tab would go.
    /// </summary>
    private static void WriteTabOrder(Window window, string path)
    {
        var lines = new List<string>();
        var seen = new HashSet<DependencyObject>();
        var next = new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.Next);
        window.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First));
        // Links in the explanation are content elements, not UI elements: both kinds are stops.
        for (var i = 0; i < 400 && System.Windows.Input.FocusManager.GetFocusedElement(window) is DependencyObject element && seen.Add(element); i++)
        {
            var peer = element switch
            {
                UIElement ui => System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(ui),
                ContentElement content => System.Windows.Automation.Peers.ContentElementAutomationPeer.CreatePeerForElement(content),
                _ => null,
            };
            var name = peer?.GetName() ?? "";
            var label = $"{i + 1,3}  {peer?.GetLocalizedControlType() ?? "?"}  \"{name}\"  {element.GetType().Name}"
                + (element is FrameworkElement { Name.Length: > 0 } fe ? $" #{fe.Name}" : "")
                + (name.Length == 0 ? "  NO NAME" : "");
            lines.Add(label);
            if (ReadingBox.Around(element)?.GoToLink(forward: true) == true) continue;
            if (element is UIElement u) u.MoveFocus(next);
            else if (element is ContentElement c) c.MoveFocus(next);
        }
        // Then what a screen reader finds when it goes through the elements, texts and headings included, and what is wrong with it.
        var view = window is MainWindow main ? (FrameworkElement)main.GetService(PageRegistry.Of(((MainViewModel)main.DataContext).CurrentPage).View)! : (FrameworkElement)window.Content;
        lines.AddRange(["", "read out in this order"]);
        lines.AddRange(AccessAudit.Read(view).Select(h => $"{(h.Level > 0 ? $"H{h.Level}" : "  ")} {(h.IsStop ? "stop" : "    ")}{(h.IsOff ? " off" : "    ")} {h}{(h.Help.Length > 0 ? $"  help: {h.Help}" : "")}".ReplaceLineEndings(" ")));
        lines.AddRange(["", "problems"]);
        lines.AddRange(AccessAudit.Problems(view, window is MainWindow ? 1 : 2, off: true));
        using var writer = new StreamWriter(OutputFile(path));
        foreach (var line in lines) writer.WriteLine(line);
    }

    /// <summary>The --shot-scale of this run: PNG pixels per layout pixel, on top of the screen's own scaling.</summary>
    private static double _shotScale = 1;

    private static void SaveScreenshot(Window window, string path)
    {
        if (window.Content is FrameworkElement root) SaveVisual(root, window, path);
    }

    private static void SaveSplash(string path, double scale)
    {
        var look = StartWindow.Look([.. Environment.GetCommandLineArgs().Skip(1)], AppSettings.FilePath, (key, _) => Loc.Instance[key]);
        var (width, height, pixels) = Optimizer.Core.Interop.SplashWindow.Render(look, scale);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96 * scale, 96 * scale, PixelFormats.Bgr32, null, pixels, width * 4)));
        using var stream = OutputFile(path);
        encoder.Save(stream);
    }

    /// <summary>Renders one element (a window's content, or a popup that is not part of the window) to a PNG file.</summary>
    private static void SaveVisual(FrameworkElement root, Window window, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        var w = (int)Math.Round(root.ActualWidth * dpi.DpiScaleX * _shotScale);
        var h = (int)Math.Round(root.ActualHeight * dpi.DpiScaleY * _shotScale);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var background = window.TryFindResource("ApplicationBackgroundBrush") as Brush ?? Brushes.Black;
            dc.DrawRectangle(background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            // The window's own area, 1:1: content drawn past the edge (after --width) would otherwise squeeze the picture.
            var area = new Rect(0, 0, root.ActualWidth, root.ActualHeight);
            dc.DrawRectangle(new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = area }, null, area);
        }
        var bitmap = new RenderTargetBitmap(w, h, dpi.PixelsPerInchX * _shotScale, dpi.PixelsPerInchY * _shotScale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = OutputFile(path);
        encoder.Save(stream);
    }

    /// <summary>
    /// A file a developer switch writes (report, screenshot, timings). Whoever starts the exe names the path, and the
    /// elevated app writes with administrator rights: then only a new file is created, an existing one is never
    /// overwritten.
    /// </summary>
    private static FileStream OutputFile(string path) =>
        new(path, DataPaths.ProcessIsElevated ? FileMode.CreateNew : FileMode.Create, FileAccess.Write, FileShare.None);
}
