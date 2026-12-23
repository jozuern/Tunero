using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Optimizer.App.Services;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// The small "i" for what does not need to be read every time (a legend, how a list is counted, the rest of a page's
/// intro), on a <see cref="Wpf.Ui.Controls.Button"/>: the styles IntroInfo and CaptionInfo in App.xaml put one right after
/// a text. Its tooltip shows the text on hover, a
/// click or Enter opens it for the keyboard and touch (text takes no focus), and screen readers get it as the button's
/// help text. WPF-UI's own button is kept: its style is found by type, which a subclass would not match; and a button inside the
/// text's inlines made WPF draw the text smaller.
/// </summary>
public static class InfoTip
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(InfoTip),
        new PropertyMetadata(null, OnTextChanged));

    public static string? GetText(DependencyObject d) => (string?)d.GetValue(TextProperty);

    public static void SetText(DependencyObject d, string? value) => d.SetValue(TextProperty, value);

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Wpf.Ui.Controls.Button button) Show(button, (string?)e.NewValue);
    }

    private static void Show(Wpf.Ui.Controls.Button button, string? text)
    {
        if (button.Tag is not System.Windows.Controls.TextBlock tipText)
        {
            tipText = new System.Windows.Controls.TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 400 };
            var tip = new ToolTip { Content = tipText };
            button.Tag = tipText;
            button.ToolTip = tip;
            button.Appearance = ControlAppearance.Transparent;
            button.Padding = new Thickness(4);
            button.VerticalAlignment = VerticalAlignment.Center;
            button.Icon = new SymbolIcon { Symbol = SymbolRegular.Info16 };
            button.SetBinding(AutomationProperties.NameProperty, new Binding("[Info_More]") { Source = Loc.Instance, Mode = BindingMode.OneWay });
            OpenOnClick(button, tip);
        }
        tipText.Text = text;
        AutomationProperties.SetHelpText(button, text ?? "");
        button.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>What opened the tip by hand; WPF closes only the tips it opened itself, so such a tip needs an end of its own.</summary>
    internal enum OpenedBy { Nothing, Mouse, KeyboardOrTouch }

    /// <summary>
    /// Whether a tip opened by hand closes: when the button loses the keyboard focus, when another place is pressed and when
    /// the button goes (another page). Leaving with the pointer closes it only after a mouse click: after a tap or Enter the
    /// pointer was never the reason it is open. A tip that opened on hover is WPF's to close, with its safe area between
    /// the button and the tip.
    /// </summary>
    internal static bool ClosesOn(OpenedBy by, RoutedEvent happened) =>
        by != OpenedBy.Nothing && (by == OpenedBy.Mouse || happened != UIElement.MouseLeaveEvent);

    private static void OpenOnClick(Wpf.Ui.Controls.Button button, ToolTip tip)
    {
        var by = OpenedBy.Nothing;
        Window? window = null;
        void Close(object sender, RoutedEventArgs e)
        {
            if (ClosesOn(by, e.RoutedEvent)) tip.IsOpen = false;
        }
        // A press on the button itself is left to its Click, which closes the open tip.
        void Pressed(object sender, MouseButtonEventArgs e)
        {
            if (!button.IsMouseOver) Close(sender, e);
        }
        button.Click += (_, _) =>
        {
            if (tip.IsOpen)
            {
                tip.IsOpen = false;
                return;
            }
            by = InputManager.Current.MostRecentInputDevice is MouseDevice && Stylus.CurrentStylusDevice is null ? OpenedBy.Mouse : OpenedBy.KeyboardOrTouch;
            tip.PlacementTarget = button;
            tip.IsOpen = true;
            window = Window.GetWindow(button);
            if (window is not null) window.PreviewMouseDown += Pressed;
        };
        button.LostKeyboardFocus += Close;
        button.MouseLeave += Close;
        button.Unloaded += Close;
        tip.Closed += (_, _) =>
        {
            // The hover tip that the press closed can report it only after the click has opened the tip again.
            if (tip.IsOpen) return;
            by = OpenedBy.Nothing;
            if (window is not null) window.PreviewMouseDown -= Pressed;
            window = null;
        };
    }
}
