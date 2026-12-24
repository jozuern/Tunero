using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

public partial class PerformancePage : UserControl
{
    public PerformancePage()
    {
        InitializeComponent();
        // The page and its view model both live as long as the window.
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is not MainViewModel { Performance: { Benchmark: { } benchmark, PlayCheck: { } playCheck } }) return;
            benchmark.PropertyChanging += Benchmark_PropertyChanging;
            benchmark.PropertyChanged += Benchmark_PropertyChanged;
            playCheck.PropertyChanged += PlayCheck_PropertyChanged;
            if (Application.Current?.MainWindow is { } window)
                window.Activated += (_, _) =>
                {
                    benchmark.WindowActivated();
                    playCheck.WindowActivated();
                };
        };
        Loaded += (_, _) =>
        {
            ShowChosenGame();
            ShowGameToCheck();
        };
    }

    private int _gamesShown, _gamesToCheck;

    /// <summary>The same for "What limits my game".</summary>
    private void ShowGameToCheck()
    {
        if (PlayCheck is not { } playCheck || playCheck.GamesChosen == _gamesToCheck || !IsLoaded) return;
        _gamesToCheck = playCheck.GamesChosen;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            PlayButton.BringIntoView();
            // While something records the list is off: the button that stops it is not.
            if (PlayGame.IsEnabled) PlayGame.Focus();
            else PlayButton.Focus();
        });
    }

    private PlayCheckViewModel? PlayCheck => (DataContext as MainViewModel)?.Performance.PlayCheck;

    private void PlayCheck_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayCheckViewModel.GamesChosen)) ShowGameToCheck();
        // The Delete button is gone with the result it deleted.
        if (e.PropertyName == nameof(PlayCheckViewModel.Deleted)) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => PlayGame.Focus());
    }

    /// <summary>A game's row on the Games page opened this one: the benchmark with the game picked comes into view, with the focus.</summary>
    private void ShowChosenGame()
    {
        if (Benchmark is not { } benchmark || benchmark.GamesChosen == _gamesShown || !IsLoaded) return;
        _gamesShown = benchmark.GamesChosen;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            BenchmarkGame.BringIntoView();
            BenchmarkGame.Focus();
        });
    }

    private BenchmarkViewModel? Benchmark => (DataContext as MainViewModel)?.Performance.Benchmark;

    /// <summary>The benchmark's game list reads the running programs again each time it opens (step 1: start the game, then pick it).</summary>
    private void Games_DropDownOpened(object? sender, EventArgs e)
    {
        if (Benchmark?.RefreshProcessesCommand is { } refresh && refresh.CanExecute(null)) refresh.Execute(null);
    }

    // A run turns its button off, and a button that is off loses the keyboard focus to nowhere: it goes to Stop for as long
    // as the run lasts and then back. Only when it was on the button (or on Stop): somebody who went elsewhere stays there.

    private Button? _pressed;
    private bool _moveFocus;

    private void Capture_Click(object sender, RoutedEventArgs e) => _pressed = sender as Button;

    private void Benchmark_PropertyChanging(object? sender, PropertyChangingEventArgs e)
    {
        // IsFocused, not IsKeyboardFocused: the game has the keyboard when a run ends.
        if (e.PropertyName == nameof(BenchmarkViewModel.IsCapturing) && Benchmark is { } benchmark)
            _moveFocus = benchmark.IsCapturing ? StopCapture.IsFocused : _pressed?.IsFocused == true;
    }

    private void Benchmark_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BenchmarkViewModel.GamesChosen)) ShowChosenGame();
        if (e.PropertyName != nameof(BenchmarkViewModel.IsCapturing) || !_moveFocus) return;
        // Once the bindings have shown Stop, or turned the button on again.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => (Benchmark?.IsCapturing == true ? StopCapture : _pressed)?.Focus());
    }
}
