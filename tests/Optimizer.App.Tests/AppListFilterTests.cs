using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Xml.Linq;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Tests;

namespace Optimizer.App.Tests;

/// <summary>
/// Install &amp; update without winget or WMI: the reviewed list filtered by the search field and the category box, in the
/// order of the usage profile, and the drivers tab's verdict (or why the drivers could not be read). Nothing is read
/// from this PC: the drivers come from the test, the installed programs from the fake scan result (none). One test
/// switches the language, so the class runs in the collection that keeps such tests apart.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed partial class AppListFilterTests : IDisposable
{
    private readonly AppFixture _app = new();

    public void Dispose() => _app.Dispose();

    private AppsViewModel ListPage(Func<string?> goal)
    {
        var page = new AppsViewModel(_app.Host, _app.Services, _app.Dialogs) { UsageGoal = goal };
        page.ShowApps();
        return page;
    }

    private static string Category(AppRow row) => row.App.Category;

    [Fact]
    public void AGamingProfileKeepsTheCatalogOrderOthersStartWithBrowsers()
    {
        var goal = "gaming";
        var page = ListPage(() => goal);
        Assert.Equal(CatalogData.Current.Apps.Apps.Count, page.ShownApps.Count);
        Assert.Equal(CatalogData.Current.Apps.Apps[0].Category, Category(page.ShownApps[0]));
        Assert.Equal(page.AppCategories.Skip(1).Select(c => c.Key), page.ShownApps.Select(Category).Distinct());

        // Another profile: browsers, communication, media and tools first, the game launchers and streaming last.
        goal = "everyday";
        page.FollowUsage();
        var order = page.ShownApps.Select(Category).Distinct().ToList();
        Assert.Equal(["browsers", "communication", "media", "tools"], order.Take(4));
        Assert.Equal(["launchers", "streaming"], order.TakeLast(2));
        Assert.Equal(order, page.AppCategories.Skip(1).Select(c => c.Key));
        Assert.Equal(Loc.Instance["Apps_AllCategories"], page.AppCategories[0].Text);
        // One heading per category, above its first row.
        Assert.Equal(order.Count, page.ShownApps.Count(r => r.GroupHeader is not null));
        Assert.NotNull(page.ShownApps[0].GroupHeader);
    }

    [Fact]
    public void TheSearchAndTheCategoryFilterTheList()
    {
        var page = ListPage(() => "gaming");
        var steam = CatalogData.Current.Apps.Apps.First(a => a.Id == "Valve.Steam");

        page.WingetQuery = "steam";
        Assert.Contains(page.ShownApps, r => r.App.Id == steam.Id);
        Assert.All(page.ShownApps, r => Assert.True(r.Name.Contains("steam", StringComparison.OrdinalIgnoreCase) || r.App.Id.Contains("steam", StringComparison.OrdinalIgnoreCase)));
        // The first row shown carries its category's heading, whatever row was first before.
        Assert.NotNull(page.ShownApps[0].GroupHeader);
        Assert.False(page.AppsNoMatch);

        page.WingetQuery = "";
        page.AppCategory = "browsers";
        Assert.NotEmpty(page.ShownApps);
        Assert.All(page.ShownApps, r => Assert.Equal("browsers", Category(r)));

        page.WingetQuery = "nothing is called like this";
        Assert.Empty(page.ShownApps);
        Assert.True(page.AppsNoMatch);

        page.WingetQuery = "";
        page.AppCategory = "";
        Assert.Equal(page.Apps.Count, page.ShownApps.Count);
    }

    [Fact]
    public async Task TheDriversTabSaysWhichDriversAreOld()
    {
        var today = DateTime.Today;
        var page = new AppsViewModel(_app.Host, _app.Services, _app.Dialogs)
        {
            ReadProblemDevices = () => [],
            ReadDrivers = () =>
            [
                new DriverRow("Old Graphics", "DISPLAY", "Contoso", "Contoso", "1.0", today.AddYears(-3), "oem1.inf", "PCI\\1"),
                new DriverRow("New Network", "NET", "Contoso", "Contoso", "2.0", today.AddDays(-10), "oem2.inf", "PCI\\2"),
                new DriverRow("Old Chipset", "SYSTEM", "Contoso", "Contoso", "3.0", today.AddYears(-4), "oem3.inf", "PCI\\3"),
            ],
        };
        await page.LoadDriversAsync();
        Assert.Equal(3, page.Drivers.Count);
        Assert.Null(page.DriversError);
        // Only graphics, network and audio count as old, as the rows' own caution says.
        Assert.Equal(Loc.Instance.Format("Drv_SummaryOld", "Old Graphics"), page.DriversSummary);

        Assert.Equal(Loc.Instance["Drv_SummaryOk"], AppsViewModel.Summary([], read: true));
        Assert.Null(AppsViewModel.Summary([], read: false));
    }

    /// <summary>
    /// Windows' own drivers stand last, under a heading that says how they are updated, without a link. No row repeats that
    /// its package gives no real date: for a part of Windows that means nothing.
    /// </summary>
    [Fact]
    public async Task WindowsOwnDriversAreAGroupOfTheirOwn()
    {
        var page = new AppsViewModel(_app.Host, _app.Services, _app.Dialogs)
        {
            ReadProblemDevices = () => [],
            ReadDrivers = () =>
            [
                new DriverRow("Standard NVM Express Controller", "SCSIADAPTER", "Microsoft", "Microsoft", "10.0", new DateTime(2006, 6, 21), "stornvme.inf", @"PCI\VEN_144D&DEV_A808\1"),
                new DriverRow("Headset", "MEDIA", "Contoso", "Contoso", "1.0", DateTime.Today.AddDays(-10), "oem3.inf", @"USB\VID_046D&PID_0AB5\2"),
                new DriverRow("Bluetooth Device", "BLUETOOTH", "Microsoft", "Microsoft", "10.0", new DateTime(2006, 6, 21), "tdibth.inf", @"BTH\MS_RFCOMM\3"),
                new DriverRow("Graphics", "DISPLAY", "NVIDIA", "NVIDIA", "1.0", DateTime.Today.AddDays(-10), "oem1.inf", @"PCI\VEN_10DE&DEV_2C02\4"),
            ],
        };
        await page.LoadDriversAsync();
        Assert.Equal(["Graphics", "Headset", "Standard NVM Express Controller", "Bluetooth Device"], page.Drivers.Select(d => d.Device));
        Assert.Equal([Loc.Instance.Format("Drv_GroupFrom", "NVIDIA"), Loc.Instance["Drv_GroupOther"], Loc.Instance["Drv_GroupWindows"], null], page.Drivers.Select(d => d.GroupHeader));
        Assert.Null(page.Drivers[2].GroupUrl);
        Assert.All(page.Drivers.Skip(2), d => Assert.Equal("", d.AgeText));
    }

    /// <summary>
    /// A device without a driver has no class and so no row among the drivers: it stands first, once, and the tab does not
    /// say that all is well. When the device states could not be read, it says neither.
    /// </summary>
    [Fact]
    public async Task DevicesThatDoNotWorkComeFirst()
    {
        AppsViewModel Page(Func<IReadOnlyList<ProblemDevice>> problems) => new(_app.Host, _app.Services, _app.Dialogs)
        {
            ReadProblemDevices = problems,
            ReadDrivers = () =>
            [
                new DriverRow("Graphics", "DISPLAY", "NVIDIA", "NVIDIA", "1.0", DateTime.Today.AddDays(-10), "oem1.inf", @"PCI\VEN_10DE&DEV_2C02\1"),
                new DriverRow("Wi-Fi", "NET", "Contoso", "Contoso", "2.0", DateTime.Today.AddDays(-10), "oem2.inf", @"PCI\VEN_8086&DEV_2725\2"),
            ],
        };
        var page = Page(() =>
        [
            new ProblemDevice(@"PCI\VEN_8086&DEV_15F3\3", "Ethernet Controller", DeviceUse.Network, 28, "PCI 8086:15F3"),
            new ProblemDevice(@"PCI\VEN_8086&DEV_2725\2", "Wi-Fi", DeviceUse.Network, 10, "PCI 8086:2725"),
        ]);
        await page.LoadDriversAsync();
        Assert.Equal(["Ethernet Controller (PCI 8086:15F3)", "Wi-Fi", "Graphics"], page.Drivers.Select(d => d.Device));
        Assert.Equal((Loc.Instance["Drv_GroupProblem"], null), (page.Drivers[0].GroupHeader, page.Drivers[1].GroupHeader));
        Assert.EndsWith(Loc.Instance.Format("Drv_StateNoDriver", 28), page.Drivers[0].ToString(), StringComparison.Ordinal);
        Assert.Equal(Loc.Instance.Format("Drv_SummaryProblem", "Ethernet Controller (PCI 8086:15F3), Wi-Fi"), page.DriversSummary);

        var fine = Page(() => []);
        await fine.LoadDriversAsync();
        Assert.Equal(Loc.Instance["Drv_SummaryOk"], fine.DriversSummary);

        var unread = Page(() => throw new InvalidOperationException("test"));
        await unread.LoadDriversAsync();
        Assert.Equal(2, unread.Drivers.Count);
        Assert.Null(unread.DriversSummary);
    }

    /// <summary>
    /// A language switch hands the category and sort boxes their options with new texts. A real ComboBox drops its
    /// selection with the old options and writes null into the bound property: the page puts the choice back, so the box
    /// does not stand empty and the list keeps its filter.
    /// </summary>
    [Fact]
    public void ALanguageSwitchKeepsTheChosenCategoryAndSort()
    {
        var language = Loc.Instance.Language;
        var page = ListPage(() => "gaming");
        var programs = new ProgramsViewModel(_app.Host, _app.Services, _app.Dialogs);
        string? category = null, sort = null;
        object? shownCategory = null, shownSort = null;
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var categories = Box(page, nameof(AppsViewModel.AppCategories), nameof(AppsViewModel.AppCategory));
                var sorts = Box(programs, nameof(ProgramsViewModel.ProgramSorts), nameof(ProgramsViewModel.ProgramSort));
                categories.SelectedValue = "browsers";
                sorts.SelectedValue = "size";

                Loc.Instance.SetLanguage(language == "de" ? "en" : "de");
                page.RelabelFilters();
                programs.RelabelSort();

                (category, sort) = (page.AppCategory, programs.ProgramSort);
                (shownCategory, shownSort) = (categories.SelectedValue, sorts.SelectedValue);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                Loc.Instance.SetLanguage(language);
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();

        Assert.Null(error);
        Assert.Equal("browsers", category);
        Assert.Equal("size", sort);
        Assert.Equal("browsers", shownCategory);
        Assert.Equal("size", shownSort);
        Assert.All(page.ShownApps, r => Assert.Equal("browsers", Category(r)));
    }

    [GeneratedRegex(@"^\{Binding DataContext\.Apps\.(\w+),")]
    private static partial Regex AppsCommand();

    /// <summary>
    /// The tab's list holds a part above and one below the app rows. Scrolled to its end, WPF reuses an app row's container
    /// for the part below, and for a moment the row's buttons ask their commands about that part: a command that takes only
    /// app rows throws then ("Something went wrong" in 1.8.1 and 1.8.2).
    /// </summary>
    [Fact]
    public void TheRowCommandsTakeEveryItemOfTheList()
    {
        var page = ListPage(() => "gaming");
        var row = XDocument.Load(Path.Combine(RepoPaths.App, "Views", "AppsPage.xaml")).Descendants()
            .Single(e => e.Name.LocalName == "DataTemplate" && (string?)e.Attribute("DataType") == "{x:Type vm:AppRow}");
        var commands = row.Descendants().Where(e => (string?)e.Attribute("CommandParameter") == "{Binding}")
            .Select(e => AppsCommand().Match((string?)e.Attribute("Command") ?? "").Groups[1].Value).ToList();
        Assert.Equal(["InstallCommand", "UpdateAppCommand"], commands);
        foreach (var name in commands)
        {
            var command = (ICommand)typeof(AppsViewModel).GetProperty(name)!.GetValue(page)!;
            foreach (var item in new object[] { new AppsListHead(), page.ShownApps[0], new AppsListFoot() })
                Assert.Null(Record.Exception(() => command.CanExecute(item)));
        }
    }

    /// <summary>A box bound like the ones on the pages: the options as its list, the chosen key both ways.</summary>
    private static System.Windows.Controls.ComboBox Box(PageViewModel page, string options, string chosen)
    {
        var box = new System.Windows.Controls.ComboBox { SelectedValuePath = nameof(FilterOption.Key), DataContext = page };
        box.SetBinding(System.Windows.Controls.ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding(options));
        box.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedValueProperty,
            new System.Windows.Data.Binding(chosen) { Mode = System.Windows.Data.BindingMode.TwoWay });
        return box;
    }

    /// <summary>A broken WMI fails the drivers alone: the tab says why, and nothing claims that no driver is old.</summary>
    [Fact]
    public async Task AFailedDriverReadIsSaidInTheDriversTabOnly()
    {
        var host = _app.Host;
        host.CurrentPage = Page.Debloat;
        var page = new AppsViewModel(host, _app.Services, _app.Dialogs) { ReadProblemDevices = () => [], ReadDrivers = () => throw new COMException("RPC server unavailable") };

        await page.LoadDriversAsync();

        Assert.Empty(page.Drivers);
        Assert.Null(page.DriversSummary);
        Assert.Equal(Loc.Instance.Format("Drv_ReadFailed", "RPC server unavailable"), page.DriversError);
        Assert.Empty(host.Results);
    }
}
