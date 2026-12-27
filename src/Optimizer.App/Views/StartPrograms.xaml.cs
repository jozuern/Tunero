using System.Windows;
using System.Windows.Controls;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>What starts at sign-in for the simple view: a card for each program with what it does, a word on whether it can be off, and its switch.</summary>
/// <remarks>A Grid and no UserControl: what folds in a short window (<see cref="HeadFold"/>) is looked for in the whole page.</remarks>
public partial class StartPrograms : Grid
{
    public StartPrograms()
    {
        InitializeComponent();
        RowFocus.Keep(Programs);
    }

    private void OnMore(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: StartLine line } button) StartMenu.Open(button, line, simple: true);
    }

    /// <summary>The link goes with the click: the focus moves to the search it belongs to.</summary>
    private void ShowAll_Click(object sender, RoutedEventArgs e) => SearchBox.Focus();
}
