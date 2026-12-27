using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>"Before and after" on the Games page: the guided test (<see cref="BeforeAfterViewModel"/>).</summary>
public partial class BeforeAfterView : UserControl
{
    public BeforeAfterView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) => Follow(IsLoaded ? e.NewValue as BeforeAfterViewModel : null);
        // The page's list drops a row far out of view and builds it anew later; the test lives as long as the window.
        Loaded += (_, _) => Follow(DataContext as BeforeAfterViewModel);
        Unloaded += (_, _) => Follow(null);
    }

    private BeforeAfterViewModel? _test;
    private bool _moveFocus;

    private void Follow(BeforeAfterViewModel? test)
    {
        if (_test == test) return;
        if (_test is not null)
        {
            _test.PropertyChanging -= Test_PropertyChanging;
            _test.PropertyChanged -= Test_PropertyChanged;
        }
        _test = test;
        if (test is null) return;
        test.PropertyChanging += Test_PropertyChanging;
        test.PropertyChanged += Test_PropertyChanged;
    }

    // Every step has buttons of its own, and one that goes takes the keyboard focus with it: the focus goes on to the heading
    // of the new step, which is read out. Only when it was in here: somebody who went elsewhere meanwhile stays there.

    private void Test_PropertyChanging(object? sender, PropertyChangingEventArgs e)
    {
        // The logical focus: the game has the keyboard when the runs end.
        if (e.PropertyName == nameof(BeforeAfterViewModel.Step))
            _moveFocus = FocusManager.GetFocusedElement(FocusManager.GetFocusScope(this)) is Visual focused && IsAncestorOf(focused);
    }

    private void Test_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(BeforeAfterViewModel.Step) || !_moveFocus || sender is not BeforeAfterViewModel test) return;
        _moveFocus = false;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (test.IsClosed)
            {
                StartButton.Focus();
                return;
            }
            Headings.Focus(StepHeading, test.Spoken);
            UpdateLayout();
            // The focus only brings the heading to the lower edge: what the step asks for is under it.
            BringIntoView(new Rect(0, -8, ActualWidth, Window.GetWindow(this)?.ActualHeight ?? ActualHeight));
        });
    }

    /// <summary>The list reads the running programs again each time it opens: start the game, then pick it.</summary>
    private void Games_DropDownOpened(object? sender, EventArgs e)
    {
        if ((DataContext as BeforeAfterViewModel)?.Benchmark.RefreshProcessesCommand is { } refresh && refresh.CanExecute(null)) refresh.Execute(null);
    }
}
