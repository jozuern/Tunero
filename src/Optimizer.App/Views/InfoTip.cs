using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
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
            button.Click += (_, _) =>
            {
                tip.PlacementTarget = button;
                tip.IsOpen = !tip.IsOpen;
            };
        }
        tipText.Text = text;
        AutomationProperties.SetHelpText(button, text ?? "");
        button.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
}
