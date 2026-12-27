using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class PowerPlanPage : UserControl
{
    /// <summary>The width of the battery's column, and the narrowest list that has room for it.</summary>
    private const double BatteryWidth = 168, BatteryFrom = 460;

    public PowerPlanPage()
    {
        InitializeComponent();
        RowFocus.Keep(Table);
        Table.SizeChanged += (_, _) => ShowBattery();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) PropertyChangedEventManager.RemoveHandler(old.PowerPlan, OnBattery, nameof(PowerPlanViewModel.HasBattery));
            if (e.NewValue is MainViewModel now) PropertyChangedEventManager.AddHandler(now.PowerPlan, OnBattery, nameof(PowerPlanViewModel.HasBattery));
            ShowBattery();
        };
        ShowBattery();
    }

    private void OnBattery(object? sender, PropertyChangedEventArgs e) => ShowBattery();

    /// <summary>The one column that depends on the PC and not only on the width: the other ones are the list's own (TableColumn).</summary>
    private void ShowBattery()
    {
        var shown = DataContext is MainViewModel { PowerPlan.HasBattery: true } && Table.ActualWidth >= BatteryFrom;
        Table.Resources["Battery"] = new GridLength(shown ? BatteryWidth : 0);
        Table.Resources["BatteryShown"] = shown ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The link is gone after its click: the keyboard goes on at the search box.</summary>
    private void HiddenMatches_Click(object sender, RoutedEventArgs e) => SettingSearch.Focus();
}
