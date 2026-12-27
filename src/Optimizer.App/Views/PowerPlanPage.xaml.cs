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
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) PropertyChangedEventManager.RemoveHandler(old.PowerPlan, OnBattery, nameof(PowerPlanViewModel.HasBattery));
            if (e.NewValue is MainViewModel now) PropertyChangedEventManager.AddHandler(now.PowerPlan, OnBattery, nameof(PowerPlanViewModel.HasBattery));
            LayOut();
        };
        LayOut();
    }

    private void OnBattery(object? sender, PropertyChangedEventArgs e) => LayOut();

    /// <summary>A PC with a battery has one more column, and those behind it need a wider list: the names keep their room.</summary>
    private void LayOut()
    {
        var battery = DataContext is MainViewModel { PowerPlan.HasBattery: true };
        Table.SetFrom("Battery", battery ? 560 : double.PositiveInfinity);
        Table.SetFrom("Default", battery ? 780 : 620);
        Table.SetFrom("By", battery ? 940 : 780);
    }

    /// <summary>The link is gone after its click: the keyboard goes on at the search box.</summary>
    private void HiddenMatches_Click(object sender, RoutedEventArgs e) => SettingSearch.Focus();
}
