using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>Rows of a grouped list (Remove apps) reach UI Automation through their group. Nothing reads the system.</summary>
public sealed class ItemListAutomationTests
{
    private sealed record Row(string Group, string Name);

    [Fact]
    public void TheRowsOfAGroupedListReachScreenReaders()
    {
        List<string> names = [];
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var view = new ListCollectionView(new List<Row> { new("Media apps", "Clipchamp"), new("Media apps", "Sound Recorder"), new("Xbox", "Xbox app") });
                view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Row.Group)));
                var button = new FrameworkElementFactory(typeof(Button));
                button.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(Row.Name)));
                var list = new ItemList
                {
                    ItemsSource = view,
                    ItemTemplate = new DataTemplate { VisualTree = button },
                    Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = new FrameworkElementFactory(typeof(ItemsPresenter)) },
                };
                list.GroupStyle.Add(new GroupStyle());
                list.Measure(new Size(400, 600));
                list.Arrange(new Rect(0, 0, 400, 600));
                list.UpdateLayout();

                void Walk(AutomationPeer peer)
                {
                    if (peer.GetAutomationControlType() == AutomationControlType.Button) names.Add(peer.GetName());
                    foreach (var child in peer.GetChildren() ?? []) Walk(child);
                }
                Walk(UIElementAutomationPeer.CreatePeerForElement(list));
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
        Assert.Equal(["Clipchamp", "Sound Recorder", "Xbox app"], names);
    }
}
