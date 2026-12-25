using System.Windows;
using System.Windows.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// Why a button or switch is off: "Choose a game first". The mouse gets it as a tooltip, a screen reader reads it after the
/// name (WPF takes a tooltip as the help text of a control that has none). Only while the control is off, and only for one
/// without a tooltip of its own.
/// </summary>
public static class WhyOff
{
    /// <summary>The reason.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(WhyOff), new PropertyMetadata(OnReason));

    /// <summary>The reason while Tunero runs without administrator rights; it goes before <see cref="TextProperty"/>.</summary>
    public static readonly DependencyProperty AdminProperty = DependencyProperty.RegisterAttached("Admin", typeof(string), typeof(WhyOff), new PropertyMetadata(OnReason));

    private static readonly DependencyProperty ShownProperty = DependencyProperty.RegisterAttached("Shown", typeof(string), typeof(WhyOff));

    public static string? GetText(DependencyObject element) => (string?)element.GetValue(TextProperty);
    public static void SetText(DependencyObject element, string? value) => element.SetValue(TextProperty, value);
    public static string? GetAdmin(DependencyObject element) => (string?)element.GetValue(AdminProperty);
    public static void SetAdmin(DependencyObject element, string? value) => element.SetValue(AdminProperty, value);

    private static void OnReason(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement control) return;
        control.IsEnabledChanged -= OnEnabledChanged;
        control.IsEnabledChanged += OnEnabledChanged;
        Show(control);
    }

    private static void OnEnabledChanged(object sender, DependencyPropertyChangedEventArgs e) => Show((FrameworkElement)sender);

    private static void Show(FrameworkElement control)
    {
        var reason = control.IsEnabled ? null : Reason(GetText(control), GetAdmin(control), Environment.IsPrivilegedProcess);
        var shown = (string?)control.GetValue(ShownProperty);
        if (control.ToolTip is { } own && !Equals(own, shown)) return;
        control.SetValue(ShownProperty, reason);
        if (reason is null) control.ClearValue(FrameworkElement.ToolTipProperty);
        else control.ToolTip = reason;
        ToolTipService.SetShowOnDisabled(control, true);
    }

    internal static string? Reason(string? text, string? admin, bool elevated) =>
        !elevated && !string.IsNullOrEmpty(admin) ? admin : string.IsNullOrEmpty(text) ? null : text;
}
