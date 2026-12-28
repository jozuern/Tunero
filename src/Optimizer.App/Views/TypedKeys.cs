using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Optimizer.App.Views;

/// <summary>
/// Escape and Enter are keys and no text. Windows hands them on as characters too, and the search by typing of WPF's lists
/// takes them for the start of a name: a character that is not written counts as the start of every one, so Escape on a row
/// went to the first row, and on a closed drop-down it chose the first entry.
/// </summary>
internal static class TypedKeys
{
    /// <summary>Once at start, for every list and drop-down of the app.</summary>
    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(Selector), UIElement.PreviewTextInputEvent, new TextCompositionEventHandler(OnPreviewTextInput));

    private static void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (e.OriginalSource is not TextBoxBase && e.Text.Length > 0 && e.Text.All(char.IsControl)) e.Handled = true;
    }
}
