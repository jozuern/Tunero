using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using Optimizer.Core.Tests;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

public sealed class ProgressRingTests
{
    /// <summary>
    /// The ring turns while it is seen and rests otherwise, also when its page is taken out of the window and put back while
    /// the ring is hidden: there WPF-UI's own template starts turning again, and the window is redrawn until the app closes.
    /// </summary>
    [Fact]
    public void ARingNobodySeesDoesNotTurn()
    {
        var steps = new List<(string Step, bool Turns)>();
        var focusable = true;
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var ring = new ProgressRing { IsIndeterminate = true, Width = 16, Height = 16, Style = RingStyle() };
                var page = new Grid { Children = { ring } };
                var root = new Grid { Width = 100, Height = 100 };
                root.Children.Add(page);
                using var source = new HwndSource(new HwndSourceParameters("test") { WindowStyle = 0, Width = 100, Height = 100 }) { RootVisual = root };
                void Note(string step)
                {
                    Dispatcher.CurrentDispatcher.Invoke(root.UpdateLayout, DispatcherPriority.ApplicationIdle);
                    steps.Add((step, Arcs(ring).Any(a => a.HasAnimatedProperties)));
                }
                Note("shown");
                focusable = ring.Focusable;
                ring.Visibility = Visibility.Collapsed;
                Note("hidden");
                ring.Visibility = Visibility.Visible;
                Note("next work");
                ring.Visibility = Visibility.Collapsed;
                root.Children.Remove(page);
                Note("page closed");
                root.Children.Add(page);
                Note("page opened again");
                ring.Visibility = Visibility.Visible;
                Note("shown again");
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
        Assert.False(focusable, "the ring is a Tab stop");
        Assert.Equal([("shown", true), ("hidden", false), ("next work", true), ("page closed", false), ("page opened again", false), ("shown again", true)], steps);
    }

    /// <summary>The app's style as App.xaml has it, without WPF-UI's underneath.</summary>
    private static Style RingStyle()
    {
        var app = XDocument.Load(Path.Combine(RepoPaths.App, "App.xaml"));
        var style = new XElement(app.Descendants().Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute("TargetType") == "{x:Type ui:ProgressRing}"));
        style.Attribute("BasedOn")!.Remove();
        foreach (var name in app.Root!.Attributes().Where(a => a.IsNamespaceDeclaration && a.Name.LocalName is "x" or "ui")) style.SetAttributeValue(name.Name, name.Value);
        // The converter only sets the width of the line; the parser cannot look it up in the library.
        return (Style)XamlReader.Parse(style.ToString().Replace(", Converter={StaticResource ProgressThicknessConverter}", ""));
    }

    private static IEnumerable<Arc> Arcs(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is Arc arc) yield return arc;
            foreach (var below in Arcs(child)) yield return below;
        }
    }
}
