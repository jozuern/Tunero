using System.Windows;
using System.Windows.Media;
using Optimizer.App.Views;

namespace Optimizer.App.Tests;

/// <summary>Text that is easy to read in both themes, with the theme files of the UI library as they are.</summary>
public sealed class SolidTextTests
{
    [Theory]
    [InlineData("Light", 0xF3, 0xFB)]
    [InlineData("Dark", 0x27, 0x32)]
    public void TextLetsNothingThroughAndHasEnoughContrast(string theme, int page, int card) => SingleThread.Run(() =>
    {
        _ = Application.Current;   // makes pack:// a known scheme
        var app = new ResourceDictionary();
        app.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/Wpf.Ui;component/Resources/Theme/{theme}.xaml") });
        var before = ((SolidColorBrush)app["TextFillColorSecondaryBrush"]).Color;
        Assert.True(before.A < 255, "the theme has solid text now: SolidText can go");

        SolidText.Apply(app, theme == "Light" ? SolidText.OnLight : SolidText.OnDark);
        foreach (var key in new[] { "TextFillColorPrimaryBrush", "TextFillColorSecondaryBrush", "TextFillColorTertiaryBrush", "TextFillColorDisabledBrush" })
            Assert.Equal(255, ((SolidColorBrush)app[key]).Color.A);
        foreach (var surface in new[] { page, card })
        {
            Assert.InRange(Contrast(app, "TextFillColorPrimaryBrush", surface), 10, 21);
            Assert.InRange(Contrast(app, "TextFillColorSecondaryBrush", surface), 5.5, 12);
        }

        // Another theme starts from its own colors, and takes the place of these.
        var solid = ((SolidColorBrush)app["TextFillColorSecondaryBrush"]).Color;
        var dictionaries = app.MergedDictionaries.Count;
        SolidText.Apply(app, theme == "Light" ? SolidText.OnLight : SolidText.OnDark);
        Assert.Equal((solid, dictionaries), (((SolidColorBrush)app["TextFillColorSecondaryBrush"]).Color, app.MergedDictionaries.Count));
        SolidText.Remove(app);
        Assert.Equal(before, ((SolidColorBrush)app["TextFillColorSecondaryBrush"]).Color);
        return Task.CompletedTask;
    });

    private static double Contrast(ResourceDictionary app, string key, int surface)
    {
        var text = Luminance(((SolidColorBrush)app[key]).Color);
        var under = Luminance(Color.FromRgb((byte)surface, (byte)surface, (byte)surface));
        return (Math.Max(text, under) + 0.05) / (Math.Min(text, under) + 0.05);
    }

    /// <summary>As WCAG 2 defines it.</summary>
    private static double Luminance(Color c)
    {
        static double Part(byte v) => v / 255.0 is var s && s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
    }
}
