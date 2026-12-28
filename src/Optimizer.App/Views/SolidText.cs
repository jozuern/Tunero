using System.Windows;
using System.Windows.Media;

namespace Optimizer.App.Views;

/// <summary>
/// Text colors without transparency. The Fluent themes give text a black or white that lets the surface through, and WPF
/// corrects the edges of letters after it has mixed that in: on the screen the grays came out paler than meant in the light
/// theme (contrast 3.2 instead of 6 to 1) and brighter in the dark one. Pictures made with <c>--screenshot</c> are drawn
/// another way and do not show it.
/// </summary>
public static class SolidText
{
    /// <summary>The surface the colors are mixed with: the page in the light theme, a card in the dark one, the harder of the two each time.</summary>
    public static readonly Color OnLight = Color.FromRgb(0xF3, 0xF3, 0xF3), OnDark = Color.FromRgb(0x32, 0x32, 0x32);

    /// <summary>The solid brushes, in a dictionary of their own.</summary>
    private sealed class Layer : ResourceDictionary;

    /// <summary>
    /// Lays a solid brush over every text brush of the loaded theme that lets something through. They come as one dictionary
    /// that replaces the one of the theme before: WPF looks at every element again for each change of the app's resources, and
    /// brush by brush a theme switch took twice as long.
    /// </summary>
    public static void Apply(ResourceDictionary app, Color surface)
    {
        var layer = new Layer();
        var themes = app.MergedDictionaries.Where(d => d is not Layer).Reverse().ToList();
        foreach (var key in themes.SelectMany(KeysOf).Where(IsText).Distinct(StringComparer.Ordinal))
        {
            if (themes.Select(d => d[key]).FirstOrDefault(v => v is not null) is not SolidColorBrush { Color.A: > 0 and < 255 } brush) continue;
            var solid = new SolidColorBrush(Mix(brush.Color, surface, brush.Opacity));
            solid.Freeze();
            layer[key] = solid;
        }
        var at = PlaceOf(app);
        if (at < 0) app.MergedDictionaries.Add(layer);
        else app.MergedDictionaries[at] = layer;
    }

    /// <summary>The theme's own colors again (a Windows contrast theme has solid ones).</summary>
    public static void Remove(ResourceDictionary app)
    {
        if (PlaceOf(app) is >= 0 and var at) app.MergedDictionaries.RemoveAt(at);
    }

    private static int PlaceOf(ResourceDictionary app)
    {
        for (var i = 0; i < app.MergedDictionaries.Count; i++)
            if (app.MergedDictionaries[i] is Layer) return i;
        return -1;
    }

    private static bool IsText(string key) => key.StartsWith("TextFillColor", StringComparison.Ordinal) || key.Contains("Foreground", StringComparison.Ordinal);

    private static IEnumerable<string> KeysOf(ResourceDictionary dictionary) =>
        dictionary.Keys.OfType<string>().Concat(dictionary.MergedDictionaries.SelectMany(KeysOf));

    private static Color Mix(Color text, Color surface, double opacity)
    {
        var share = text.A / 255.0 * opacity;
        byte Part(byte over, byte under) => (byte)Math.Round(over * share + under * (1 - share));
        return Color.FromRgb(Part(text.R, surface.R), Part(text.G, surface.G), Part(text.B, surface.B));
    }
}
