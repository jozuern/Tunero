using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Optimizer.Core.Tests;

/// <summary>Rules for the app's XAML that a screenshot cannot show.</summary>
public partial class XamlRulesTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    /// <summary>
    /// A hand cursor set on a TabItem reaches the whole tab's content (its mouse events route through the TabItem), so every
    /// text and card on a page with tabs showed as clickable. The hand belongs on the header inside the tab's template.
    /// </summary>
    [Fact]
    public void TabItemsSetNoCursorForTheirContent()
    {
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(RepoPaths.App, "*.xaml", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var doc = XDocument.Load(file);
            var relative = Path.GetRelativePath(RepoPaths.App, file);
            foreach (var style in doc.Descendants(Presentation + "Style").Where(s => TabItemType().IsMatch((string?)s.Attribute("TargetType") ?? "")))
                if (style.Elements(Presentation + "Setter").Any(s => (string?)s.Attribute("Property") == "Cursor"))
                    offenders.Add($"{relative}: a TabItem style sets Cursor");
            foreach (var item in doc.Descendants(Presentation + "TabItem").Where(i => i.Attribute("Cursor") is not null))
                offenders.Add($"{relative}: a TabItem sets Cursor");
        }
        Assert.Empty(offenders);
    }

    /// <summary>
    /// Tab headers stand in one row that never wraps (SelectorTabs and SelectorTabHeaders in App.xaml), or over the page as the
    /// sections of its place (SectionTabs): WPF's TabPanel, also inside WPF-UI's TabControl template, broke a long row into
    /// two, stretched the tabs and moved the selected row down.
    /// </summary>
    [Fact]
    public void TabRowsNeverWrap()
    {
        var offenders = new List<string>();
        foreach (var (relative, doc) in AppXaml())
        {
            foreach (var panel in doc.Descendants(Presentation + "TabPanel"))
                offenders.Add($"{relative}:{((IXmlLineInfo)panel).LineNumber}: a TabPanel (wraps; use the SelectorTabs style)");
            foreach (var tabs in doc.Descendants(Presentation + "TabControl"))
                if ((string?)tabs.Attribute("Style") is not "{StaticResource SelectorTabs}" && (string?)tabs.Attribute("Template") != "{StaticResource SelectorTabHeaders}")
                    offenders.Add($"{relative}:{((IXmlLineInfo)tabs).LineNumber}: a TabControl without the SelectorTabs style");
        }
        Assert.Empty(offenders);
    }

    /// <summary>
    /// The card's own class has no style of its own type, so without a named one WPF finds no template and draws nothing: the
    /// first card of a page was simply missing.
    /// </summary>
    [Fact]
    public void ACardThatIsPressedNamesItsStyle() =>
        Assert.Empty(from page in AppXaml()
                     from card in page.Doc.Descendants().Where(e => e.Name.LocalName == "ClickCard")
                     where card.Attribute("Style") is null && !card.Elements().Any(e => e.Name.LocalName == "ClickCard.Style")
                     select $"{page.Relative}:{((IXmlLineInfo)card).LineNumber}");

    /// <summary>
    /// What stretches but has a greatest width stands in the middle of the space that is left (WPF centers it): the progress
    /// bar of the driver delays floated to the right of the text above it. A column with MaxWidth keeps it at the left.
    /// </summary>
    [Fact]
    public void WhatStretchesHasNoGreatestWidth() =>
        Assert.Empty(from page in AppXaml()
                     from element in page.Doc.Descendants()
                     where (string?)element.Attribute("HorizontalAlignment") == "Stretch" && element.Attribute("MaxWidth") is not null
                     select $"{page.Relative}:{((IXmlLineInfo)element).LineNumber}: a {element.Name.LocalName} with MaxWidth that stretches");

    /// <summary>
    /// The two dialogs that size themselves to their content: whatever can get long (the names and values of a batch, the
    /// notes, a list of folders) is in one scroll viewer, and that viewer in the row that takes what is left. Undo all with
    /// twenty changes cut off their names and showed none of the values, with the buttons still in reach. The confirmation's
    /// viewer is the one in the template of its list, which builds only the rows in view.
    /// </summary>
    [Theory]
    [InlineData("ConfirmWindow.xaml", "SummaryText", "NoteBars", "ItemNames", "ShowChangesButton", "ChangeList")]
    [InlineData("MessageWindow.xaml", "BodyText", "WarningBar", "DetailsText")]
    public void ADialogsLongPartsScroll(string file, params string[] parts)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var doc = XDocument.Load(Path.Combine(RepoPaths.App, "Views", file));
        var root = doc.Root!.Elements(Presentation + "Grid").Single();
        Assert.Equal(["Auto", "*", "Auto"], root.Element(Presentation + "Grid.RowDefinitions")!.Elements().Select(r => (string?)r.Attribute("Height")));
        foreach (var part in parts)
        {
            var element = doc.Descendants().Single(e => (string?)e.Attribute(x + "Name") == part);
            var viewer = Assert.Single(element.Ancestors().Where(a => a.Name == Presentation + "ScrollViewer").Concat(element.Ancestors()
                .Where(a => a.Name.LocalName == "ItemList").SelectMany(a => a.Elements().Where(e => e.Name.LocalName == "ItemList.Template")).Descendants(Presentation + "ScrollViewer")));
            Assert.Null(viewer.Attribute("MaxHeight"));
            Assert.Equal("1", (string?)viewer.Ancestors().First(a => a.Parent == root).Attribute("Grid.Row"));
        }
    }

    /// <summary>
    /// The navigation uses NavItem (Views/NavItem.cs): WPF-UI's own item gives screen readers no way to open a page. It needs
    /// the switch that removes the ItemsControl's item wrapper.
    /// </summary>
    [Fact]
    public void TheNavigationRailIsReachableForScreenReaders()
    {
        var window = File.ReadAllText(Path.Combine(RepoPaths.App, "Views", "MainWindow.xaml"));
        Assert.DoesNotContain("<ui:NavigationViewItem ", window);
        Assert.DoesNotContain("<ui:NavigationViewItemHeader ", window);
        // The window builds the items in code, from the place registry.
        var code = File.ReadAllText(Path.Combine(RepoPaths.App, "Views", "MainWindow.xaml.cs"));
        Assert.DoesNotContain("new NavigationViewItem", code.Replace("new NavigationViewItemSeparator", ""));
        Assert.Contains("NavItem.For(place)", code);
        var project = File.ReadAllText(Path.Combine(RepoPaths.App, "Optimizer.App.csproj"));
        Assert.Contains("\"Switch.System.Windows.Controls.ItemsControlDoesNotSupportAutomation\" Value=\"true\"", project);
    }

    /// <summary>
    /// Cards take their padding from CardPadding (App.xaml), so a page does not show three paddings in a row. The exceptions
    /// below differ on purpose; each says why in a comment next to the card.
    /// </summary>
    [Fact]
    public void CardsUseTheSharedPadding()
    {
        // (file, padding) -> how many cards may have it, and why
        var allowed = new Dictionary<(string File, string Padding), (int Count, string Reason)>
        {
            [("Views/HardwarePage.xaml", "16")] = (1, "the tiles in a grid: the same space on every side"),
            [("Views/OverviewPage.xaml", "24")] = (1, "the verdict: the page's one large card, with more room around its sentence than a row has"),
            [("Views/OverviewPage.xaml", "16")] = (1, "the tiles in a grid: the same space on every side"),
            [("Views/OverviewPage.xaml", "0")] = (4, "cards that hold several rows: the rows set their own insets, and the lines between them reach the edges"),
            [("Views/InstallMediaPage.xaml", "16")] = (1, "the finished build: room around a 48 px check mark and a subtitle"),
            [("Views/StoragePage.xaml", "0,8")] = (2, "list cards whose rows' highlights come nearer the edges; the rows set their own insets"),
        };
        var found = new Dictionary<(string File, string Padding), List<string>>();
        foreach (var (relative, doc) in AppXaml())
            foreach (var card in doc.Descendants().Where(e => e.Name.LocalName is "Card" or "CardControl" or "ClickCard"))
                if ((string?)card.Attribute("Padding") is { } padding && !padding.StartsWith('{'))
                {
                    var key = (relative, padding);
                    if (!found.TryGetValue(key, out var lines))
                        found[key] = lines = [];
                    lines.Add($"{relative}:{((IXmlLineInfo)card).LineNumber}: {card.Name.LocalName} Padding=\"{padding}\"");
                }
        var offenders = found
            .Where(f => !allowed.TryGetValue(f.Key, out var allow) || f.Value.Count > allow.Count)
            .SelectMany(f => f.Value)
            .Select(l => l + " (use {StaticResource CardPadding}, or add the card to the allow list with its reason)")
            .ToList();
        Assert.Empty(offenders);
    }

    /// <summary>
    /// A long list builds only the rows in view, so Ctrl+Down has to scroll one whose rows have headings (Headings.InRows). A
    /// list without them must not say so: every press would build all its rows once and find nothing.
    /// </summary>
    [Fact]
    public void OnlyListsWithHeadingsInTheirRowsSaySo()
    {
        var lists = AppXaml().SelectMany(f => f.Doc.Descendants().Where(e => (string?)e.Attribute("Style") == "{StaticResource VirtualCardList}").Select(e => (f.Relative, List: e))).ToList();
        Assert.True(lists.Count > 3);
        Assert.Contains(lists, l => HasHeadings(l.List));
        Assert.All(lists, l => Assert.True(HasHeadings(l.List) == l.List.Attributes().Any(a => a.Name.LocalName == "Headings.InRows" && a.Value == "True"), $"{l.Relative}:{((IXmlLineInfo)l.List).LineNumber}"));

        // A table whose rows stand in groups: the names of the groups are its headings, while it has them (they go with a search,
        // a filter or an order of columns): bound, not always true.
        var tables = AppXaml().SelectMany(f => f.Doc.Descendants().Where(e => e.Name.LocalName == "TableList" && e.Attribute("GroupCommand") is not null).Select(e => (f.Relative, f.Doc, List: e))).ToList();
        Assert.True(tables.Count > 1);
        Assert.All(tables, t => Assert.True(t.List.Attributes().Any(a => a.Name.LocalName == "Headings.InRows" && a.Value.StartsWith("{Binding", StringComparison.Ordinal))
            && t.Doc.Descendants().Where(e => e.Name.LocalName == "DataTemplate").Any(HasHeadings), $"{t.Relative}: the groups of the table are no headings"));

        static bool HasHeadings(XElement list) => list.Descendants().Any(e => e.Attribute("AutomationProperties.HeadingLevel") is not null || (string?)e.Attribute("Style") is "{StaticResource SectionHeader}");
    }

    /// <summary>
    /// A fixed reason ("Choose a game first.") is untrue while something else keeps the control off, such as its own work that
    /// still runs: it names the condition it is about (WhyOff.When). A control that only the code turns on has no other one.
    /// </summary>
    [Fact]
    public void AFixedReasonNamesItsCondition()
    {
        var reasons = AppXaml().SelectMany(f => f.Doc.Descendants().Where(e => Own(e, "Text") is not null).Select(e => (f.Relative, Control: e))).ToList();
        Assert.True(reasons.Count > 10);
        Assert.Empty(reasons.Where(r => Own(r.Control, "Text")!.StartsWith("{l:Tr", StringComparison.Ordinal) && Own(r.Control, "When") is null && (string?)r.Control.Attribute("IsEnabled") != "False")
            .Select(r => $"{r.Relative}:{((IXmlLineInfo)r.Control).LineNumber}: {Own(r.Control, "Text")}"));

        static string? Own(XElement control, string property) => control.Attributes().FirstOrDefault(a => a.Name.LocalName == "WhyOff." + property)?.Value;
    }

    /// <summary>
    /// WPF-UI's title bar buttons carry an icon only: every window with one names them once loaded (IconButtonNames), not
    /// only the main window, so a screen reader and Voice Access do not meet a nameless Close button in a dialog.
    /// </summary>
    [Fact]
    public void EveryTitleBarGetsButtonNames()
    {
        var windows = AppXaml().Where(x => x.Doc.Descendants().Any(e => e.Name.LocalName == "TitleBar")).Select(x => x.Relative).ToList();
        Assert.True(windows.Count >= 4, $"only {windows.Count} windows with a title bar found");
        var missing = windows.Where(w => !File.ReadAllText(Path.Combine(RepoPaths.App, w + ".cs")).Contains("IconButtonNames.Apply(this)", StringComparison.Ordinal)).ToList();
        Assert.Empty(missing);
    }

    /// <summary>
    /// The line a list shows when it is empty or nothing matches uses the EmptyState style (App.xaml), so empty states
    /// look the same on every page. A text counts as one when its text key or the property that shows it ends in Empty,
    /// NoMatch or _None, or its text is bound to an EmptyText property: name new empty states that way. Not a list's empty
    /// state, so not covered: the Storage page before its first analysis (a centered title under a large icon) and the
    /// result line "No duplicates found".
    /// </summary>
    [Fact]
    public void EmptyStatesUseTheSharedStyle()
    {
        var offenders = new List<string>();
        var count = 0;
        foreach (var (relative, doc) in AppXaml())
            foreach (var text in doc.Descendants().Where(e => e.Name.LocalName == "TextBlock"))
            {
                var textValue = (string?)text.Attribute("Text") ?? "";
                var key = TrKey().Match(textValue) is { Success: true } m ? m.Groups[1].Value : null;
                var isEmptyState = (key is not null && EmptyName().IsMatch(key))
                                   || BoundToEmptyText().IsMatch(textValue)
                                   || ShownWhenEmpty().IsMatch((string?)text.Attribute("Visibility") ?? "");
                if (!isEmptyState)
                    continue;
                count++;
                if ((string?)text.Attribute("Style") != "{StaticResource EmptyState}")
                    offenders.Add($"{relative}:{((IXmlLineInfo)text).LineNumber}: {textValue} (use Style=\"{{StaticResource EmptyState}}\")");
            }
        Assert.Empty(offenders);
        // The rule finds what it is meant to find: a rename that hides every empty state from it fails here
        Assert.True(count >= 15, $"only {count} empty states found");
    }

    /// <summary>
    /// A switch says what it is or what state it is in (App.xaml, before SettingSwitch): a setting in a card shows On or Off
    /// (SettingSwitch), a filter has its label as Content, a row's switch names the row's state with OnContent and OffContent
    /// bindings (or its own style, as TweakSwitch). On and Off written out next to a switch belong in SettingSwitch.
    /// </summary>
    [Fact]
    public void SwitchesSayWhatTheyShow()
    {
        // (file, IsChecked binding) -> why the switch shows none of these. Empty: the install media cards had On or Off in a
        // summary left of the switch, the only switches in the app with the state on the other side.
        var allowed = new Dictionary<(string File, string IsChecked), string>();
        var offenders = new List<string>();
        foreach (var (relative, doc) in AppXaml())
            foreach (var toggle in doc.Descendants().Where(e => e.Name.LocalName == "ToggleSwitch"))
            {
                var on = (string?)toggle.Attribute("OnContent");
                var ok = (string?)toggle.Attribute("Style") == "{StaticResource SettingSwitch}"
                         || (toggle.Attribute("Content") is not null && on is null)
                         || (on?.StartsWith("{Binding", StringComparison.Ordinal) ?? false)
                         || (on is null && toggle.Elements().Any(e => e.Name.LocalName == "ToggleSwitch.Style"))
                         || allowed.ContainsKey((relative, (string?)toggle.Attribute("IsChecked") ?? ""));
                if (!ok)
                    offenders.Add($"{relative}:{((IXmlLineInfo)toggle).LineNumber}: a ToggleSwitch without SettingSwitch, a label or its state words");
            }
        Assert.Empty(offenders);
    }

    /// <summary>
    /// Tab and screen readers land on an expander's header toggle, not on the expander: the toggle takes the expander's
    /// AutomationProperties.Name (Views/ExpanderToggle.cs). Without one, Narrator said only "button".
    /// </summary>
    [Fact]
    public void ExpandersHaveAName()
    {
        var offenders = new List<string>();
        var count = 0;
        foreach (var (relative, doc) in AppXaml())
            foreach (var expander in doc.Descendants().Where(e => e.Name.LocalName is "CardExpander" or "Expander"))
            {
                count++;
                if (expander.Attribute("AutomationProperties.Name") is null)
                    offenders.Add($"{relative}:{((IXmlLineInfo)expander).LineNumber}: an expander without AutomationProperties.Name");
            }
        Assert.Empty(offenders);
        Assert.True(count >= 9, $"only {count} expanders found");
    }

    /// <summary>
    /// A style with a key replaces the theme's own, and with it the mark around the control that has the keyboard focus:
    /// the page tabs looked the same with and without it. BasedOn keeps the mark, or the style sets one.
    /// </summary>
    [Fact]
    public void StylesWithAKeyKeepTheFocusMark()
    {
        string[] focusable = ["TabItem", "Button", "ToggleButton", "RepeatButton", "RadioButton", "CheckBox", "ComboBox", "ListBoxItem", "ListViewItem", "TreeViewItem", "TextBox", "Expander", "ToggleSwitch", "HyperlinkButton", "DropDownButton", "ClickCard", "ReadingBox"];
        var offenders = new List<string>();
        var count = 0;
        foreach (var (relative, doc) in AppXaml())
            foreach (var style in doc.Descendants(Presentation + "Style"))
            {
                var type = StyleTarget().Match((string?)style.Attribute("TargetType") ?? "").Groups[1].Value;
                if (!focusable.Contains(type)) continue;
                count++;
                var setters = style.Elements(Presentation + "Setter").ToList();
                var mark = setters.Find(s => (string?)s.Attribute("Property") == "FocusVisualStyle");
                var never = setters.Exists(s => (string?)s.Attribute("Property") is "Focusable" or "IsTabStop" or "KeyboardNavigation.IsTabStop" && (string?)s.Attribute("Value") == "False");
                // A template can draw its own mark (the group rows of Storage).
                never |= style.Descendants(Presentation + "Trigger").Any(t => (string?)t.Attribute("Property") == "IsKeyboardFocused");
                if (mark is null ? style.Attribute("BasedOn") is null && !never : (string?)mark.Attribute("Value") == "{x:Null}" && !never)
                    offenders.Add($"{relative}:{((IXmlLineInfo)style).LineNumber}: a {type} style without BasedOn or FocusVisualStyle");
            }
        Assert.Empty(offenders);
        Assert.True(count >= 8, $"only {count} styles found");
    }

    /// <summary>A button that shows only an icon needs a name: a screen reader said "button".</summary>
    [Fact]
    public void ButtonsWithoutATextHaveAName()
    {
        var offenders = new List<string>();
        var count = 0;
        foreach (var (relative, doc) in AppXaml())
            foreach (var button in doc.Descendants().Where(e => e.Name.LocalName is "Button" or "ToggleButton" or "DropDownButton" or "HyperlinkButton" or "ToggleSwitch"))
            {
                if (button.Attribute("Content") is not null || button.Ancestors().Any(a => a.Name.LocalName == "ControlTemplate")) continue;
                var texts = button.Descendants().Where(e => e.Name.LocalName is "TextBlock" or "Run");
                // InfoTip names its button itself ("More information")
                if (texts.Any() || button.Attributes().Any(a => a.Name.LocalName == "InfoTip.Text")) continue;
                count++;
                // One with an x:Name can get its text or name in the code of its window.
                var name = (string?)button.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Name");
                var code = Directory.GetFiles(Path.GetDirectoryName(Path.Combine(RepoPaths.App, relative))!, Path.GetFileNameWithoutExtension(relative) + ".*.cs");
                if (name is not null && code.Any(c => Regex.IsMatch(File.ReadAllText(c), $@"\b{name}\.Content = |SetName\({name},"))) continue;
                if (button.Attribute("AutomationProperties.Name") is null) offenders.Add($"{relative}:{((IXmlLineInfo)button).LineNumber}: a {button.Name.LocalName} without a text or a name");
            }
        Assert.Empty(offenders);
        Assert.True(count >= 10, $"only {count} buttons found");
    }

    /// <summary>
    /// A tool or setting the search knows by name is on a page under that name, or marks its place with v:SearchPlace.Key:
    /// the search opened the page and left the keyboard and the screen reader at its start.
    /// </summary>
    [Fact]
    public void EveryPlaceOfTheSearchIsInThePages()
    {
        var pages = string.Concat(AppXaml().Select(x => x.Doc.ToString()));
        // The rows a page builds in code: by their key, or as "Quick_" + the id of the fix.
        var rows = string.Concat(new[] { RepoPaths.App, Path.Combine(RepoPaths.App, "..", "Optimizer.Core") }.SelectMany(p => Directory.EnumerateFiles(p, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.EndsWith("SearchIndex.cs", StringComparison.Ordinal) && !f.EndsWith("PageRegistry.cs", StringComparison.Ordinal)).Select(File.ReadAllText));
        var keys = SearchEntry().Matches(File.ReadAllText(Path.Combine(RepoPaths.App, "Services", "SearchIndex.cs"))).Select(m => m.Groups[1].Value).ToList();
        Assert.True(keys.Count >= 60, $"only {keys.Count} entries found");
        // The steps of the Overview, which open as a list
        var missing = keys.Where(k => k != "Advisor_Title" && !pages.Contains($":Tr {k}}}", StringComparison.Ordinal) && !pages.Contains($":Tr {k},", StringComparison.Ordinal) && !rows.Contains($"\"{k}\"", StringComparison.Ordinal) && !(k.StartsWith("Quick_", StringComparison.Ordinal) && rows.Contains($"\"{k[6..]}\"", StringComparison.Ordinal)) && !pages.Contains($"SearchPlace.Key=\"{k}\"", StringComparison.Ordinal)).ToList();
        Assert.Empty(missing);
    }

    /// <summary>
    /// KeyboardNavigation.TabIndex orders Tab stops and Tab groups only. On a scroll viewer that is neither, WPF ignored it,
    /// and the tab headers of every SelectorTabs page came after the whole tab content.
    /// </summary>
    [Fact]
    public void TabIndexSitsOnAStopOrAGroup()
    {
        var offenders = new List<string>();
        foreach (var (relative, doc) in AppXaml())
            foreach (var scroll in doc.Descendants(Presentation + "ScrollViewer"))
                if (scroll.Attribute("KeyboardNavigation.TabIndex") is not null && scroll.Attribute("KeyboardNavigation.TabNavigation") is null)
                    offenders.Add($"{relative}:{((IXmlLineInfo)scroll).LineNumber}: KeyboardNavigation.TabIndex on a ScrollViewer (no Tab stop or group)");
        Assert.Empty(offenders);

        // The tab row is the group: index 1, before the content's 2
        var app = XDocument.Load(Path.Combine(RepoPaths.App, "App.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var tabs = app.Descendants(Presentation + "Style").Single(s => (string?)s.Attribute(x + "Key") == "SelectorTabs");
        var row = tabs.Descendants(Presentation + "StackPanel").Single(p => (string?)p.Attribute("IsItemsHost") == "True");
        Assert.Equal("1", (string?)row.Attribute("KeyboardNavigation.TabIndex"));
    }

    /// <summary>
    /// TextFillColorTertiaryBrush measures 3.25:1 on a light card, below the 4.5:1 WCAG AA asks for small text. It is for
    /// placeholders, disabled or ended text and icons (3:1 is enough for those); a line that says something uses the
    /// secondary brush. The exceptions below are those cases.
    /// </summary>
    [Fact]
    public void TertiaryTextIsOnlyForPlaceholdersAndDisabledText()
    {
        var allowed = new Dictionary<string, (int Count, string Reason)>
        {
            ["Views/ConfirmWindow.xaml"] = (1, "a value that already is what the change writes, so it reads as no change"),
            ["Views/PerformancePage.xaml"] = (3, "the placeholders of the two game pickers, and the rows of programs that ended"),
            ["Views/BeforeAfterView.xaml"] = (1, "the placeholder of the game picker, as on the Performance page"),
            ["Views/MainWindow.xaml"] = (1, "the version under the navigation"),
            ["Views/InstallMediaPage.xaml"] = (1, "the icon of a stage that has not started"),
            ["Views/StartupParts.xaml"] = (1, "the lock icon of a service that cannot be changed"),
        };
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(RepoPaths.App, "*.xaml", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var relative = Path.GetRelativePath(RepoPaths.App, file).Replace(Path.DirectorySeparatorChar, '/');
            var count = Regex.Matches(XamlComment().Replace(File.ReadAllText(file), ""), "TextFillColorTertiaryBrush").Count;
            var allow = allowed.TryGetValue(relative, out var a) ? a.Count : 0;
            if (count > allow)
                offenders.Add($"{relative}: {count} uses of TextFillColorTertiaryBrush, {allow} allowed (use TextFillColorSecondaryBrush for text that says something)");
        }
        Assert.Empty(offenders);
    }

    /// <summary>
    /// A check box in front of a row's title has no text of its own and uses RowCheckBox (App.xaml): with WPF-UI's padding
    /// and a margin of its own, the title stood 19 px from the box instead of 8 as on Cleanup.
    /// </summary>
    [Fact]
    public void CheckBoxesWithoutTextUseTheRowStyle()
    {
        var offenders = new List<string>();
        foreach (var (relative, doc) in AppXaml())
            foreach (var box in doc.Descendants(Presentation + "CheckBox"))
                if (box.Attribute("Content") is null && !box.Elements().Any(e => !e.Name.LocalName.StartsWith("CheckBox.", StringComparison.Ordinal))
                    && (string?)box.Attribute("Style") != "{StaticResource RowCheckBox}")
                    offenders.Add($"{relative}:{((IXmlLineInfo)box).LineNumber}: a CheckBox without text and without Style=\"{{StaticResource RowCheckBox}}\"");
        Assert.Empty(offenders);
    }

    /// <summary>
    /// UI Automation leaves out a TextBlock that sits straight in a control's template (TextBlockAutomationPeer counts only
    /// one without a templated parent or one a ContentPresenter made), so screen readers skipped the title and the intro of
    /// every page with a PageHeader, and the clock line "takes several minutes" (DurationHint). Every template of the app
    /// shows its texts through a ContentPresenter and a DataTemplate. The navigation badge is the one exception: its item
    /// names the count instead (NavItem's peer reads the badge's value as its item status). So are the buttons that say all
    /// their texts in their own name and help text (SurfacesTests, TableListTests): twice would be too much.
    /// </summary>
    [Fact]
    public void OwnControlsShowTheirTextsToScreenReaders()
    {
        var offenders = new List<string>();
        var templates = 0;
        foreach (var (relative, doc) in AppXaml())
            foreach (var template in doc.Descendants(Presentation + "ControlTemplate")
                         .Where(t => (string?)t.Attribute("TargetType") is not ("{x:Type ui:InfoBadge}" or "v:StatTile" or "v:ChoiceTile" or "v:SortHead")))
            {
                templates++;
                foreach (var text in template.Descendants().Where(e => e.Name.LocalName == "TextBlock"
                             && !e.Ancestors().TakeWhile(a => a != template).Any(a => a.Name.LocalName == "DataTemplate")))
                    offenders.Add($"{relative}:{((IXmlLineInfo)text).LineNumber}: a TextBlock straight in the template of {(string?)template.Attribute("TargetType")} (show it through a ContentPresenter)");
            }
        Assert.Empty(offenders);
        Assert.True(templates >= 2, "the PageHeader and DurationHint templates were not found");
    }

    /// <summary>
    /// WPF-UI's InfoBar hides its title and message from screen readers (no automation peer, texts straight in its
    /// template): a bar with a message is a v:NoteBar. Only bars that lay their own text over an empty InfoBar
    /// (Message="") stay plain InfoBars.
    /// </summary>
    [Fact]
    public void InfoBarMessagesReachScreenReaders()
    {
        XNamespace ui = "http://schemas.lepo.co/wpfui/2022/xaml";
        var offenders = new List<string>();
        var bars = 0;
        foreach (var (relative, doc) in AppXaml())
            foreach (var bar in doc.Descendants(ui + "InfoBar"))
            {
                bars++;
                if ((string?)bar.Attribute("Message") is { Length: > 0 } || bar.Attribute("Message") is null)
                    offenders.Add($"{relative}:{((IXmlLineInfo)bar).LineNumber}: an InfoBar with a message (use v:NoteBar)");
            }
        Assert.Empty(offenders);
        Assert.True(bars >= 1, "no InfoBar found; the rule looks at the wrong namespace");
    }

    /// <summary>
    /// The text of an InfoBar without a message lies over the bar and can take several lines. WPF-UI centers the bar at one
    /// line's height, so the text ran out of it, and the result bar's solid layer showed around it as a dark box.
    /// </summary>
    [Fact]
    public void InfoBarsUnderATextStretchWithIt()
    {
        var offenders = new List<string>();
        var bars = 0;
        foreach (var (relative, doc) in AppXaml())
            foreach (var bar in doc.Descendants().Where(e => e.Name.LocalName == "InfoBar" && (string?)e.Attribute("Message") == ""))
            {
                bars++;
                if ((string?)bar.Attribute("VerticalAlignment") != "Stretch")
                    offenders.Add($"{relative}:{((IXmlLineInfo)bar).LineNumber}: an InfoBar under a text without VerticalAlignment=\"Stretch\"");
            }
        Assert.Empty(offenders);
        Assert.True(bars >= 3, $"only {bars} info bars under a text found");
    }

    /// <summary>
    /// A screen reader name contains the visible text it stands in for (WCAG 2.5.3, Label in Name), in both languages: voice
    /// control users say what they see. Settings' "Show in folder" link was named "Show the log file in its folder".
    /// </summary>
    [Fact]
    public void ScreenReaderNamesContainTheVisibleText()
    {
        var offenders = new List<string>();
        var languages = new[] { "Strings.resx", "Strings.de.resx" }
            .Select(f => (File: f, Texts: XDocument.Load(Path.Combine(RepoPaths.App, "Resources", f)).Descendants("data")
                .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "")))
            .ToList();
        var pairs = 0;
        foreach (var (relative, doc) in AppXaml())
            foreach (var element in doc.Descendants())
            {
                if (TrKey().Match((string?)element.Attribute("Content") ?? "") is not { Success: true } shown
                    || TrKey().Match((string?)element.Attribute("AutomationProperties.Name") ?? "") is not { Success: true } named)
                    continue;
                pairs++;
                foreach (var (file, texts) in languages)
                    if (texts.TryGetValue(shown.Groups[1].Value, out var visible) && texts.TryGetValue(named.Groups[1].Value, out var name)
                        && !name.Contains(visible, StringComparison.OrdinalIgnoreCase))
                        offenders.Add($"{relative}:{((IXmlLineInfo)element).LineNumber}: {file} names \"{visible}\" as \"{name}\"");
            }
        Assert.Empty(offenders);
        Assert.True(pairs >= 2, "no element with both a translated Content and a translated screen reader name was found");
    }

    /// <summary>The app's XAML files with forward-slash paths relative to the app project, line numbers kept.</summary>
    private static IEnumerable<(string Relative, XDocument Doc)> AppXaml() =>
        Directory.EnumerateFiles(RepoPaths.App, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(f => (Path.GetRelativePath(RepoPaths.App, f).Replace(Path.DirectorySeparatorChar, '/'), XDocument.Load(f, LoadOptions.SetLineInfo)));

    [GeneratedRegex(@"^(?:\{x:Type\s+)?(?:\w+:)?(\w+)\}?$")]
    private static partial Regex StyleTarget();

    [GeneratedRegex(@"\(SearchKind\.(?:Tool|Setting), \x22\w+\x22, \x22(\w+)\x22")]
    private static partial Regex SearchEntry();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex XamlComment();

    [GeneratedRegex(@"^(\{x:Type\s+)?TabItem\}?$")]
    private static partial Regex TabItemType();

    [GeneratedRegex(@"^\{\w+:Tr\s+(\w+)\}$")]
    private static partial Regex TrKey();

    [GeneratedRegex(@"(Empty|NoMatch|_None)$|^Empty_")]
    private static partial Regex EmptyName();

    [GeneratedRegex(@"^\{Binding\s+([\w.]+\.)?\w*EmptyText\}$")]
    private static partial Regex BoundToEmptyText();

    [GeneratedRegex(@"^\{Binding\s+([\w.]+\.)?\w*(Empty|NoMatch),\s*Converter=\{StaticResource\s+BoolToVisibility\}\}$")]
    private static partial Regex ShownWhenEmpty();
}
