using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>The card "Is something bothering you?" on the Overview (<see cref="SymptomCard"/>).</summary>
public partial class SymptomsView : UserControl
{
    public SymptomsView()
    {
        InitializeComponent();
        // Both lists are built again with every scan, also while the same symptom stays chosen.
        foreach (var list in new ItemsControl[] { ResultList, StepList }) RowFocus.Keep(list, () => Choice.Focus());
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) old.SymptomWanted -= OnWanted;
            if (e.NewValue is MainViewModel now) now.SymptomWanted += OnWanted;
        };
    }

    /// <summary>The search opened a symptom: its card at the top of the page, once the rows are there, and the box ready for another choice.</summary>
    private void OnWanted(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        // The focus first: it scrolls as well, but only until the box is in view at the lower edge.
        Choice.Focus();
        UpdateLayout();
        BringIntoView(new Rect(0, 0, ActualWidth, Window.GetWindow(this)?.ActualHeight ?? ActualHeight));
    }, DispatcherPriority.ContextIdle);
}
