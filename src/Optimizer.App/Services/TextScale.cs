using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Optimizer.App.Services;

/// <summary>
/// The size of everything below the title bar, for people who read close to the screen. WPF-UI's text styles have fixed
/// sizes and WPF does not follow Windows' Text size setting, so the app scales its content as a whole: type, spacing and
/// controls stay in proportion, as with "Make everything bigger". The default follows Windows' Text size; Settings offers
/// fixed sizes.
/// </summary>
public static class TextScale
{
    /// <summary>The sizes Settings offers, in percent; 0 there means "as in Windows".</summary>
    public static readonly int[] Choices = [100, 115, 130, 150];

    /// <summary>The largest scale: above it the pages no longer fit a 1080p screen at 150 % display scaling.</summary>
    public const int Max = 150;

    /// <summary>The factor in use (1 = 100 %).</summary>
    public static double Factor { get; private set; } = 1;

    /// <summary>Raised on the UI thread when <see cref="Factor"/> changes.</summary>
    public static event Action? Changed;

    /// <summary>
    /// The factor for a setting: a fixed size from Settings, or Windows' Text size (100 to 225 %) up to <see cref="Max"/>.
    /// </summary>
    public static double For(int setting, int windowsPercent) =>
        (setting > 0 ? Math.Clamp(setting, 100, Max) : Math.Clamp(windowsPercent, 100, Max)) / 100.0;

    public static void Set(double factor)
    {
        if (Math.Abs(factor - Factor) < 0.001) return;
        Factor = factor;
        ScalePopups();
        Changed?.Invoke();
    }

    /// <summary>
    /// Tips and menus open in windows of their own, which the scaled content does not reach: their styles in App.xaml take
    /// the size from this resource. A drop-down's list stands in the page and has it already.
    /// </summary>
    private static void ScalePopups()
    {
        if (Application.Current is not { } app) return;
        var size = new ScaleTransform(Factor, Factor);
        size.Freeze();
        app.Resources["PopupScale"] = size;
    }

    /// <summary>
    /// Windows' Text size (Settings, Accessibility) of the signed-in user, in percent. Windows writes it as TextScaleFactor
    /// and leaves the value out at 100 %. An elevated process with a separate administrator account reads that user's
    /// hive, as the theme does. Read-only.
    /// </summary>
    public static int WindowsPercent(string? sessionSid)
    {
        const string path = @"Software\Microsoft\Accessibility";
        try
        {
            using var key = sessionSid is not null
                ? Microsoft.Win32.Registry.Users.OpenSubKey($@"{sessionSid}\{path}") ?? Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path)
                : Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path);
            return key?.GetValue("TextScaleFactor") is int v and >= 100 and <= 225 ? v : 100;
        }
        catch (Exception)
        {
            return 100;
        }
    }

    /// <summary>
    /// Scales the content of a dialog: every element of its root grid but the title bar, whose caption buttons Windows
    /// places itself. A dialog of fixed width gets wider by the same factor, as far as the screen allows.
    /// </summary>
    public static void ApplyTo(Window window, Panel root)
    {
        var baseWidth = window.Width;
        var baseHeight = window.Height;
        var baseMaxHeight = window.MaxHeight;
        void Apply()
        {
            var f = Factor;
            var transform = f > 1.001 ? new ScaleTransform(f, f) : null;
            foreach (UIElement child in root.Children)
                if (child is FrameworkElement fe and not Wpf.Ui.Controls.TitleBar) fe.LayoutTransform = transform ?? Transform.Identity;
            var area = SystemParameters.WorkArea;
            if (!double.IsNaN(baseWidth)) window.Width = Math.Min(baseWidth * f, area.Width);
            if (!double.IsNaN(baseHeight) && window.SizeToContent == SizeToContent.Manual) window.Height = Math.Min(baseHeight * f, area.Height);
            if (!double.IsInfinity(baseMaxHeight)) window.MaxHeight = Math.Min(baseMaxHeight * f, area.Height);
        }
        Apply();
        Changed += Apply;
        window.Closed += (_, _) => Changed -= Apply;
    }
}
