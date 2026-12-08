using Optimizer.Core.Logging;

namespace Optimizer.App.Services;

public static class TaskExtensions
{
    /// <summary>
    /// Shows an error line in the window (the main view model's result bar, set by the app once the window exists); null
    /// without a window (a command line run), where the log line is all there is.
    /// </summary>
    public static Action<string>? ReportError { get; set; }

    /// <summary>
    /// Starts work from a property setter or event handler that cannot await it. A failure is logged and reported
    /// instead of being lost as an unobserved task exception.
    /// </summary>
    public static async void Forget(this Task task, string what)
    {
        try
        {
            await task;
        }
        catch (Exception ex)
        {
            Log.Error("ui", $"{what} failed", ex);
            Report();
        }
    }

    /// <summary>
    /// The message goes to the UI thread: a task forgotten on a background thread ends there, and the window may not be
    /// reached from it. Nothing may throw from here (async void ends the process on an exception).
    /// </summary>
    private static void Report()
    {
        try
        {
            if (System.Windows.Application.Current?.Dispatcher is not { } dispatcher) return;
            dispatcher.BeginInvoke(() => ReportError?.Invoke(Loc.Instance["Error_Unexpected"]));
        }
        catch (Exception ex)
        {
            Log.Warn("ui", $"error not shown: {ex.Message}");
        }
    }
}
