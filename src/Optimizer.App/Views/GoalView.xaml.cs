using System.Windows.Controls;
using System.Windows.Input;

namespace Optimizer.App.Views;

/// <summary>"What is this PC for?" with one tile per answer (MainViewModel.FirstStart).</summary>
public partial class GoalView : UserControl
{
    public GoalView()
    {
        InitializeComponent();
        KeyDown += (_, e) =>
        {
            // Esc is Cancel where there is one; at a first start there is nothing to go back to.
            if (e.Key != Key.Escape || DataContext is not ViewModels.MainViewModel { GoalChanges: true } vm) return;
            e.Handled = true;
            vm.CancelGoalCommand.Execute(null);
        };
        // Enter on an answer means it: the button is one Tab further.
        Answers.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || !ContinueButton.Command.CanExecute(null)) return;
            e.Handled = true;
            ContinueButton.Command.Execute(null);
        };
    }

    /// <summary>The keyboard goes to the marked answer, or to the first one while none is marked.</summary>
    internal void TakeFocus()
    {
        UpdateLayout();
        if (Answers.ItemContainerGenerator.ContainerFromIndex(Math.Max(0, Answers.SelectedIndex)) is ListBoxItem item) item.Focus();
        else Answers.Focus();
    }
}
