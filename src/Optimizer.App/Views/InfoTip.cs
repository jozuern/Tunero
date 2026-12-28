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
/// click, Enter or the space bar keeps it open for the keyboard and touch (text takes no focus), and screen readers get it as the button's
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
            tipText = TipText();
            var tip = new ToolTip { Content = tipText };
            button.Tag = tipText;
            button.ToolTip = tip;
            button.Appearance = ControlAppearance.Transparent;
            button.Padding = new Thickness(4);
            button.VerticalAlignment = VerticalAlignment.Center;
            button.Icon = new SymbolIcon { Symbol = SymbolRegular.Info16 };
            // A page can say what its button explains: two "More information" on one page do not tell them apart.
            if (button.ReadLocalValue(AutomationProperties.NameProperty) == DependencyProperty.UnsetValue)
                button.SetBinding(AutomationProperties.NameProperty, new Binding("[Info_More]") { Source = Loc.Instance, Mode = BindingMode.OneWay });
            var byHand = new ByHand(button, tip, () => tip.PlacementTarget = button);
            button.Click += (_, _) => byHand.Toggle(Window.GetWindow(button));
            button.MouseLeave += byHand.Close;
            button.LostKeyboardFocus += byHand.Close;
            button.Unloaded += byHand.Close;
            button.KeyDown += byHand.KeyDown;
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

    /// <summary>
    /// Opens a tip with a click or Enter and closes it again: for the info button and for a term in a page's text. The owner's
    /// Click calls <see cref="Toggle"/>; the events that take the reader away from it call <see cref="Close"/>.
    /// </summary>
    internal sealed class ByHand
    {
        private readonly IInputElement _owner;
        private readonly ToolTip _tip;
        private readonly Action _place;
        private OpenedBy _by = OpenedBy.Nothing;
        private Window? _window;

        /// <param name="place">Puts the tip where its owner is: called each time before it opens.</param>
        public ByHand(IInputElement owner, ToolTip tip, Action place)
        {
            (_owner, _tip, _place) = (owner, tip, place);
            tip.Closed += (_, _) =>
            {
                // The hover tip that the press closed can report it only after the click has opened the tip again.
                if (tip.IsOpen) return;
                _by = OpenedBy.Nothing;
                if (_window is not null) _window.PreviewMouseDown -= Pressed;
                _window = null;
            };
        }

        /// <summary>True when the tip is open now.</summary>
        public bool Toggle(Window? window)
        {
            if (_tip.IsOpen && _by != OpenedBy.Nothing) return _tip.IsOpen = false;
            // Opened by WPF because the focus or the pointer came: from now on it stays until Escape or the way on. Closed first,
            // so that WPF no longer counts it as its own to close.
            _tip.IsOpen = false;
            _by = InputManager.Current.MostRecentInputDevice is MouseDevice && Stylus.CurrentStylusDevice is null ? OpenedBy.Mouse : OpenedBy.KeyboardOrTouch;
            _place();
            _tip.IsOpen = true;
            _window = window;
            if (_window is not null) _window.PreviewMouseDown += Pressed;
            return true;
        }

        public void Close(object sender, RoutedEventArgs e)
        {
            if (ClosesOn(_by, e.RoutedEvent)) _tip.IsOpen = false;
        }

        /// <summary>Escape closes the open tip and nothing else: the details pane behind it stays.</summary>
        public void KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || !_tip.IsOpen) return;
            _tip.IsOpen = false;
            e.Handled = true;
        }

        // A press on the owner itself is left to its Click, which closes the open tip.
        private void Pressed(object sender, MouseButtonEventArgs e)
        {
            if (!_owner.IsMouseOver) Close(sender, e);
        }
    }

    /// <summary>The tip's text, as wide as a tip gets.</summary>
    internal static System.Windows.Controls.TextBlock TipText(string? text = null) => new() { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 400 };
}
