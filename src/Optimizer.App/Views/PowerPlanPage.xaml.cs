using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class PowerPlanPage : UserControl
{
    public PowerPlanPage()
    {
        InitializeComponent();
        RowFocus.Keep(Table);
        Table.SizeChanged += (_, _) => LayOut();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) PropertyChangedEventManager.RemoveHandler(old.PowerPlan, OnBattery, nameof(PowerPlanViewModel.HasBattery));
            if (e.NewValue is MainViewModel now) PropertyChangedEventManager.AddHandler(now.PowerPlan, OnBattery, nameof(PowerPlanViewModel.HasBattery));
            LayOut();
        };
        LayOut();
    }

    private void OnBattery(object? sender, PropertyChangedEventArgs e) => LayOut();

    /// <summary>
    /// The columns behind the value on mains. A PC with a battery has one more, so there the ones behind it need a wider list:
    /// the list's own columns (TableColumn) know only the width.
    /// </summary>
    private void LayOut()
    {
        var (width, battery) = (Table.ActualWidth, DataContext is MainViewModel { PowerPlan.HasBattery: true });
        Column("Battery", 168, battery && width >= 560);
        Column("Default", 168, width >= (battery ? 780 : 620));
        Column("By", 152, width >= (battery ? 940 : 780));

        void Column(string key, double wide, bool shown)
        {
            Table.Resources[key] = new GridLength(shown ? wide : 0);
            Table.Resources[key + "Shown"] = shown ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>The link is gone after its click: the keyboard goes on at the search box.</summary>
    private void HiddenMatches_Click(object sender, RoutedEventArgs e) => SettingSearch.Focus();
}
