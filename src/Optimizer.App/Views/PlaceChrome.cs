using System.Windows;

namespace Optimizer.App.Views;

/// <summary>
/// True on everything under a page whose place has its name and its sections over it (<see cref="PageFrame"/>): the page's own
/// title then says the same thing a second time and does not show (the styles PageTitle and PageHeader in App.xaml).
/// </summary>
public static class PlaceChrome
{
    public static readonly DependencyProperty InPlaceProperty = DependencyProperty.RegisterAttached("InPlace", typeof(bool), typeof(PlaceChrome),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetInPlace(DependencyObject d) => (bool)d.GetValue(InPlaceProperty);
    public static void SetInPlace(DependencyObject d, bool value) => d.SetValue(InPlaceProperty, value);
}
