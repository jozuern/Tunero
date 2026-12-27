using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Wpf.Ui.Controls;
using MenuItem = System.Windows.Controls.MenuItem;

namespace Optimizer.App.Views;

/// <summary>
/// The menus of the tables of the place Startup, built when they open: what a row can do depends on the row, and one menu for
/// each of three hundred rows would be three hundred menus nobody opens.
/// </summary>
internal static class StartMenu
{
    /// <summary>The menu of a row, under a button or the row itself, or at the pointer.</summary>
    /// <param name="simple">Without what only the full view has.</param>
    public static void Open(FrameworkElement at, StartLine line, bool atPointer = false, bool simple = false) => Open(at, Of(line, simple), atPointer);

    /// <summary>The start types for the ticked services.</summary>
    public static void OpenStartTypes(FrameworkElement at, StartTable table)
    {
        var menu = new ContextMenu();
        foreach (var type in table.StartTypes) menu.Items.Add(new MenuItem { Header = type.Text, Command = table.SetStartCommand, CommandParameter = type });
        Open(at, menu, atPointer: false);
    }

    internal static ContextMenu Of(StartLine line, bool simple = false)
    {
        var menu = new ContextMenu();
        foreach (var action in line.Actions.Where(a => !simple || !a.ForFullView))
        {
            if (action.Changes) menu.Items.Add(new Separator());
            var item = new MenuItem { Header = action.Text, Icon = new SymbolIcon { Symbol = action.Icon }, Command = action.Command, CommandParameter = action.Parameter, ToolTip = action.Tip };
            AutomationProperties.SetName(item, action.Label);
            if (action.Changes) item.SetBinding(UIElement.IsEnabledProperty, new Binding(nameof(ChangeGate.CanChange)) { Source = ChangeGate.Instance });
            menu.Items.Add(item);
        }
        return menu;
    }

    private static void Open(FrameworkElement at, ContextMenu menu, bool atPointer)
    {
        menu.PlacementTarget = at;
        menu.Placement = atPointer ? PlacementMode.MousePoint : PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
