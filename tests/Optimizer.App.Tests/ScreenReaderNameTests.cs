using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>
/// Names screen readers announce where the control that takes focus is not the one the XAML names: the header toggle of
/// an expander, a name built from two texts, a row's icon button. Nothing reads or changes the system.
/// </summary>
public sealed class ScreenReaderNameTests
{
    /// <summary>
    /// The toggle the expander's template makes takes the expander's name and follows it; a check box in the content (a
    /// ToggleButton too) keeps its own.
    /// </summary>
    [Fact]
    public void AnExpandersHeaderToggleTakesTheExpandersName()
    {
        string? toggleName = null, renamed = null, boxName = null;
        bool foundTemplateToggle = false;
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                // Content before the header toggle, so a search that took the first ToggleButton would find the check box
                var panel = new FrameworkElementFactory(typeof(StackPanel));
                panel.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
                var header = new FrameworkElementFactory(typeof(ToggleButton));
                header.SetBinding(ContentControl.ContentProperty, new System.Windows.Data.Binding(nameof(Expander.Header)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
                panel.AppendChild(header);
                var box = new CheckBox();
                AutomationProperties.SetName(box, "Tick all");
                var expander = new Expander { Template = new ControlTemplate(typeof(Expander)) { VisualTree = panel }, Header = "Group", Content = box, IsExpanded = true };
                AutomationProperties.SetName(expander, "Options for Group");
                expander.Measure(new Size(400, 400));
                expander.Arrange(new Rect(0, 0, 400, 400));

                ExpanderToggle.Bind(expander);
                var toggle = ExpanderToggle.HeaderToggle(expander);
                foundTemplateToggle = toggle is not null && toggle is not CheckBox && ReferenceEquals(toggle.TemplatedParent, expander);
                toggleName = toggle is null ? null : AutomationProperties.GetName(toggle);
                AutomationProperties.SetName(expander, "Options for Other");
                renamed = toggle is null ? null : AutomationProperties.GetName(toggle);
                boxName = AutomationProperties.GetName(box);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
        Assert.True(foundTemplateToggle);
        Assert.Equal("Options for Group", toggleName);
        Assert.Equal("Options for Other", renamed);
        Assert.Equal("Tick all", boxName);
    }

    /// <summary>
    /// A page's badge count is drawn by the badge's template, which UI Automation leaves out: the page item reports it as
    /// its item status while the badge shows, and nothing without one.
    /// </summary>
    [Fact]
    public void ANavigationBadgeIsTheItemsStatus()
    {
        string? withCount = null, hidden = null, without = null;
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var badge = new Wpf.Ui.Controls.InfoBadge { Value = "3" };
                var item = new NavItem { Content = "Overview", InfoBadge = badge };
                var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(item);
                withCount = peer.GetItemStatus();
                badge.Visibility = Visibility.Collapsed;
                hidden = peer.GetItemStatus();
                without = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(new NavItem { Content = "Tweaks" }).GetItemStatus();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
        Assert.Equal("3", withCount);
        Assert.Equal("", hidden);
        Assert.Equal("", without);
    }

    /// <summary>
    /// An info bar's message reaches screen readers: a NoteBar is a text element named after its title and message, so
    /// Narrator reads why a change is blocked. A closed bar is off screen.
    /// </summary>
    [Fact]
    public void AnInfoBarsMessageIsItsName()
    {
        string? name = null, titled = null, explicitName = null;
        AutomationControlType? type = null;
        bool closedOffscreen = false;
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var bar = new NoteBar { Title = "", Message = "Changes need administrator rights.", IsOpen = true };
                var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(bar);
                name = peer.GetName();
                type = peer.GetAutomationControlType();
                bar.Title = "Warning";
                titled = peer.GetName();
                AutomationProperties.SetName(bar, "Own name");
                explicitName = peer.GetName();
                bar.IsOpen = false;
                closedOffscreen = peer.IsOffscreen();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
        Assert.Equal("Changes need administrator rights.", name);
        Assert.Equal(AutomationControlType.Text, type);
        Assert.Equal("Warning Changes need administrator rights.", titled);
        Assert.Equal("Own name", explicitName);
        Assert.True(closedOffscreen);
    }

    /// <summary>{l:Tr Key, Format=Other}: the key's text goes into the other text, in the language in use.</summary>
    [Fact]
    public void ATextCanGoIntoAnotherText()
    {
        var converter = new TrExtension.FormatConverter("Common_OptionsFor");
        var title = Loc.Instance["Media_RemoveAppsTitle"];
        var name = (string)converter.Convert(title, typeof(string), null, CultureInfo.InvariantCulture);
        Assert.Equal(Loc.Instance.Format("Common_OptionsFor", title), name);
        Assert.Contains(title, name);
        Assert.NotEqual(title, name);
    }

    /// <summary>
    /// A build stage's title is named with its state ("Unpacking the image, Done"): the glyph shows the state only to the
    /// eye, and the name follows the state while the build runs.
    /// </summary>
    [Fact]
    public void AStageTitleIsNamedWithItsState()
    {
        var row = new MediaStageRow(Optimizer.Core.Media.MediaStage.Unpack);
        var raised = new List<string?>();
        row.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        Assert.Equal($"{Loc.Instance["Media_Stage_Unpack"]}, {Loc.Instance["Media_StageWaiting"]}", row.AccessibleName);
        row.State = MediaStageState.Done;
        Assert.Contains(nameof(MediaStageRow.AccessibleName), raised);
        Assert.Equal($"{Loc.Instance["Media_Stage_Unpack"]}, {Loc.Instance["Media_StageDone"]}", row.AccessibleName);
    }

    /// <summary>Every row's ignore button says which setting it ignores, as Undo and Details in the same row do.</summary>
    [Fact]
    public void TheIgnoreButtonOfARowNamesTheRow()
    {
        var a = new AgainstLine("x.one", "Memory compression off", "Reason", CanUndo: false);
        var b = new AgainstLine("x.two", "Game Mode off", "Reason", CanUndo: true);
        Assert.Equal(Loc.Instance.Format("Rec_AgainstIgnoreName", a.Title), a.IgnoreLabel);
        Assert.Contains(a.Title, a.IgnoreLabel);
        Assert.NotEqual(a.IgnoreLabel, b.IgnoreLabel);
    }
}
