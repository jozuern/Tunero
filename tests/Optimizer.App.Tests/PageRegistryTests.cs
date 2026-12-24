using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Tests;

namespace Optimizer.App.Tests;

[Collection(nameof(ChangeGateCollection))]
public sealed class PageRegistryTests
{
    /// <summary>Every page has one entry with a view of its own: the window navigates and the view model loads by it.</summary>
    [Fact]
    public void EveryPageIsRegisteredOnce()
    {
        Assert.Equal(Enum.GetValues<Page>().Order(), PageRegistry.All.Select(p => p.Id).Order());
        Assert.Equal(PageRegistry.All.Count, PageRegistry.All.Select(p => p.View).Distinct().Count());
        Assert.All(PageRegistry.All, p => Assert.True(typeof(System.Windows.FrameworkElement).IsAssignableFrom(p.View), p.Id.ToString()));
        Assert.Null(PageRegistry.ForView(typeof(string)));
    }

    /// <summary>
    /// A page answers every question about itself: each property of <see cref="PageInfo"/> beside the two of its constructor is
    /// required, so one added later without that word (and then forgotten on a page) fails here instead of doing nothing.
    /// </summary>
    [Fact]
    public void NoFieldCanBeLeftUndecided()
    {
        var optional = typeof(PageInfo).GetProperties().Where(p => p.SetMethod is not null && p.Name is not (nameof(PageInfo.Id) or nameof(PageInfo.View)))
            .Where(p => p.GetCustomAttribute<RequiredMemberAttribute>() is null).Select(p => p.Name);
        Assert.Empty(optional);
    }

    [Fact]
    public void NamesAreThereInBothLanguages()
    {
        var strings = new System.Resources.ResourceManager("Optimizer.App.Resources.Strings", typeof(PageInfo).Assembly);
        foreach (var key in PageRegistry.All.Select(p => p.NameKey).Concat(PageRegistry.GroupHeadings.Select(g => g.HeadingKey)))
        {
            Assert.False(string.IsNullOrEmpty(strings.GetResourceSet(System.Globalization.CultureInfo.InvariantCulture, true, true)!.GetString(key)), key);
            Assert.False(string.IsNullOrEmpty(strings.GetResourceSet(new System.Globalization.CultureInfo("de"), true, false)!.GetString(key)), key);
        }
        Assert.Equal(PageRegistry.All.Count, PageRegistry.All.Select(p => p.NameKey).Distinct().Count());
    }

    /// <summary>The navigation is built in the list's order: the pages of a group stand together, and every group but the first and the footer has a heading.</summary>
    [Fact]
    public void GroupsStandTogether()
    {
        var groups = PageRegistry.All.Select(p => p.Group).ToList();
        Assert.Equal(groups.Order(), groups);
        Assert.Equal(Enum.GetValues<PageGroup>().Except([PageGroup.Top, PageGroup.Footer]), PageRegistry.GroupHeadings.Select(g => g.Group));
    }

    /// <summary>The window starts on the one page that is not built ahead; the others have a place each.</summary>
    [Fact]
    public void EveryOtherPageIsBuiltAhead()
    {
        Assert.Equal([Page.Overview], PageRegistry.All.Where(p => p.BuildAhead is null).Select(p => p.Id));
        Assert.Equal(PageRegistry.All.Count - 1, PageRegistry.Ahead.Select(p => p.BuildAhead).Distinct().Count());
        Assert.Equal(PageRegistry.Ahead.Select(p => p.BuildAhead).Order(), PageRegistry.Ahead.Select(p => p.BuildAhead));
    }

    [Fact]
    public void PageSwitchTakesNamesAndAliasesInAnyCase()
    {
        Assert.Equal(Page.InstallMedia, PageRegistry.Named("installmedia")?.Id);
        Assert.Null(PageRegistry.Named("3"));
        Assert.Null(PageRegistry.Named(null));
        Assert.True((PageRegistry.Of(Page.Overview) with { Aliases = ["OldName"] }).IsNamed("oldname"));
        var names = PageRegistry.All.SelectMany(p => p.Aliases.Prepend(p.Id.ToString())).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>The pages of 1.x that went into others open those, in <c>--page</c> as in a link of an older text.</summary>
    [Theory]
    [InlineData("Advisor", Page.Overview)]
    [InlineData("Network", Page.Games)]
    public void AnOldPageNameOpensThePageItWentInto(string name, Page page) => Assert.Equal(page, PageRegistry.Named(name)?.Id);

    /// <summary>The navigation of 2.0: five headed groups above the footer, each page once and in this order.</summary>
    [Fact]
    public void TheNavigationHasItsGroupsAndOrder()
    {
        Assert.Equal(
        [
            (PageGroup.Top, [Page.Overview]),
            (PageGroup.Gaming, [Page.Games, Page.Performance]),
            (PageGroup.Windows, [Page.Tweaks, Page.Startup]),
            (PageGroup.CleanUp, [Page.Debloat, Page.Cleanup, Page.Storage]),
            (PageGroup.Maintain, [Page.Apps, Page.Health, Page.Tools]),
            (PageGroup.Advanced, [Page.Services, Page.InstallMedia]),
            (PageGroup.Footer, new[] { Page.Changes, Page.Hardware, Page.Settings }),
        ], PageRegistry.All.GroupBy(p => p.Group).Select(g => (g.Key, g.Select(p => p.Id).ToArray())));
        Assert.Equal(Enum.GetValues<Page>(), PageRegistry.All.Select(p => p.Id));
    }

    /// <summary>The number of tabs is the page's own: a tab too few is one the smoke run and --page-tab never open.</summary>
    [Fact]
    public void TabsAreCountedAsThePageHasThem()
    {
        XNamespace ui = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        foreach (var page in PageRegistry.All)
        {
            var tabs = XDocument.Load(Path.Combine(RepoPaths.App, "Views", page.View.Name + ".xaml")).Descendants(ui + "TabControl").SingleOrDefault();
            Assert.Equal(tabs is not null, page.Tabs is not null);
            // Startup's come from its view model (StartupViewModel.Tabs).
            if (tabs?.Attribute("ItemsSource") is null) Assert.Equal(tabs?.Elements(ui + "TabItem").Count(), page.Tabs?.Count);
        }
    }

    [Theory]
    [InlineData(Page.Tools, "Feat_Title", 2)]
    [InlineData(Page.Tools, "Prio_Title", 3)]
    [InlineData(Page.Tools, "PowerSleep_Title", 4)]
    [InlineData(Page.Tools, "Quick_Sfc", 0)]
    [InlineData(Page.Tools, "Quick_Winsock", 1)]
    [InlineData(Page.Tools, "Net_DnsServers", 1)]
    [InlineData(Page.Tools, "network.dns.quad9", 1)]
    [InlineData(Page.Games, "Games_Title", 0)]
    [InlineData(Page.Games, "Games_Profile", 0)]
    [InlineData(Page.Games, "nvidia.lowLatencyOn", 1)]
    [InlineData(Page.Games, "device.msiMode", 1)]
    [InlineData(Page.Apps, "Drv_Title", 1)]
    [InlineData(Page.Services, "Task_Any", 1)]
    [InlineData(Page.Health, "Health_Days", 0)]
    [InlineData(Page.Health, "Health_Protection", 1)]
    [InlineData(Page.Health, "Health_Disks", 2)]
    [InlineData(Page.Health, "Health_Battery", 2)]
    [InlineData(Page.Storage, "Storage_TabDuplicates", 3)]
    [InlineData(Page.Storage, "Nav_Storage", null)]
    [InlineData(Page.Startup, "Nav_Startup", null)]
    public void TheSearchFindsTheTab(Page page, string key, int? tab) => Assert.Equal(tab, PageRegistry.Of(page).Tabs!.TabOf(key));

    /// <summary>What the registry says about a page's view models is what they are.</summary>
    [Fact]
    public void ThePagesAnswersFitTheirViewModels() => SingleThread.Run(() =>
    {
        using var window = new WindowFixture();
        var usesProfile = typeof(PageViewModel).GetProperty("UsesProfile", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var shownOn = typeof(PageViewModel).GetProperty("ShownOn", BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var page in PageRegistry.All)
        {
            var models = page.ViewModels(window.Vm);
            Assert.All(models, m => Assert.Contains(page.Id, (IReadOnlyList<Page>)shownOn.GetValue(m)!));
            Assert.Equal(models.Any(m => (bool)usesProfile.GetValue(m)!), page.FollowsScan);
            Assert.True(models.Count == 0 || page.Load is not null, $"{page.Id} never loads its data");
            if (page.Preload is { } preload) Assert.Contains(preload(window.Vm), models);
            if (page.Badge is { } badge) Assert.NotNull(typeof(MainViewModel).GetProperty(badge.Property));
            if (page.Tabs is not { } tabs) continue;
            tabs.Set(window.Vm, 1);
            Assert.Equal(1, tabs.Get(window.Vm));
        }
        // Every page view model of the window belongs to a page: the language switch and the loads go by the registry.
        var all = typeof(MainViewModel).GetProperties().Where(p => p.PropertyType.IsAssignableTo(typeof(PageViewModel))).Select(p => p.GetValue(window.Vm));
        Assert.Equal(all.ToHashSet(), window.Vm.Pages.Cast<object?>().ToHashSet());
        return Task.CompletedTask;
    });
}
