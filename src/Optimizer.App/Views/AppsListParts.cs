using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>The part of the Install and update tab above the app rows: the first item of its one list.</summary>
public sealed class AppsListHead;

/// <summary>The links below the app rows: the last item of the list.</summary>
public sealed class AppsListFoot;

/// <summary>
/// The container style per item of the tab's list: the two parts are never virtualized away (they hold the search field
/// and the expanders), the app rows are.
/// </summary>
public sealed class AppsListPartSelector : StyleSelector
{
    public Style? Part { get; set; }
    public Style? Row { get; set; }

    public override Style? SelectStyle(object item, DependencyObject container) => item is AppsListHead or AppsListFoot ? Part : Row;
}

/// <summary>The items of the tab's list: the part above, the app rows the filters show, the links below.</summary>
public static class AppsListItems
{
    public static CompositeCollection For(AppsViewModel apps) =>
    [
        new AppsListHead(),
        new CollectionContainer { Collection = apps.ShownApps },
        new AppsListFoot(),
    ];
}
