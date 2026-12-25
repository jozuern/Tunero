using System.Windows;

namespace Optimizer.App.Views;

/// <summary>
/// Where the search leads when the page does not show the words of the entry: "Uninstall OneDrive" is the card OneDrive,
/// "Save snapshot" is in the menu behind More. <c>v:SearchPlace.Key="Debloat_OneDriveTitle"</c> on that text or control,
/// with the title key of the entry in <see cref="Services.SearchIndex.PageEntries"/>.
/// </summary>
public static class SearchPlace
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached("Key", typeof(string), typeof(SearchPlace));

    public static string? GetKey(DependencyObject element) => (string?)element.GetValue(KeyProperty);
    public static void SetKey(DependencyObject element, string? value) => element.SetValue(KeyProperty, value);
}
