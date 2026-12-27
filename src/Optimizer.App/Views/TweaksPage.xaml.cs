using System.ComponentModel;
using System.Windows.Controls;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>
/// Windows tweaks: every setting in one table (<see cref="TweakTableView"/>), or the few sets of the simple view
/// (<see cref="TweakSetsView"/>). Each is built when it first shows, and only the one that shows is bound.
/// </summary>
public partial class TweaksPage : UserControl
{
    private TweakTableView? _table;
    private TweakSetsView? _sets;

    public TweaksPage()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) PropertyChangedEventManager.RemoveHandler(old, OnViewChanged, nameof(MainViewModel.ShowsTweakTable));
            if (e.NewValue is not MainViewModel now) return;
            PropertyChangedEventManager.AddHandler(now, OnViewChanged, nameof(MainViewModel.ShowsTweakTable));
            ShowView(now);
        };
    }

    private void OnViewChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (DataContext is MainViewModel vm) ShowView(vm);
    }

    private void ShowView(MainViewModel vm) => Content = vm.ShowsTweakTable ? _table ??= new TweakTableView() : (object)(_sets ??= new TweakSetsView());
}
