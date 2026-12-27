using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace Optimizer.App.Views;

/// <summary>What a surface's ground and picture say: a problem of this PC, that all is well, or neither.</summary>
public enum Tone { Neutral, Accent, Success, Caution }

/// <summary>
/// The one thing a page is about, at most one per page: a picture on a tinted plate, what is the case in one sentence, a
/// line under it, and below that what the page puts in (buttons, a strip of facts). The look is in App.xaml.
/// </summary>
public class HeroCard : ContentControl
{
    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(nameof(Symbol), typeof(SymbolRegular), typeof(HeroCard), new PropertyMetadata(SymbolRegular.Empty));
    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(nameof(Tone), typeof(Tone), typeof(HeroCard), new PropertyMetadata(Tone.Neutral));
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(HeroCard), new PropertyMetadata(""));
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(HeroCard), new PropertyMetadata(null));

    public static readonly DependencyProperty ActionProperty = DependencyProperty.Register(nameof(Action), typeof(object), typeof(HeroCard), new PropertyMetadata(null));

    static HeroCard() => FocusableProperty.OverrideMetadata(typeof(HeroCard), new FrameworkPropertyMetadata(false));

    public SymbolRegular Symbol
    {
        get => (SymbolRegular)GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    public Tone Tone
    {
        get => (Tone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The page's one button, at the end of the card and under the sentence where the page is narrow; null for none.</summary>
    public object? Action
    {
        get => GetValue(ActionProperty);
        set => SetValue(ActionProperty, value);
    }

    /// <summary>The keyboard focus goes to the sentence, which a screen reader then reads: the start of the page, not a Tab stop.</summary>
    public bool FocusTitle()
    {
        ApplyTemplate();
        if (GetTemplateChild("PART_Title") is not ContentPresenter title) return false;
        title.ApplyTemplate();
        return VisualTreeHelper.GetChildrenCount(title) > 0 && VisualTreeHelper.GetChild(title, 0) is UIElement text && text.Focus();
    }
}

/// <summary>One number with its name and a note, on a tile that opens where the number comes from.</summary>
public class StatTile : Button
{
    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(nameof(Symbol), typeof(SymbolRegular), typeof(StatTile), new PropertyMetadata(SymbolRegular.Empty));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(StatTile), new PropertyMetadata("", OnWordsChanged));
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(string), typeof(StatTile), new PropertyMetadata("", OnWordsChanged));
    public static readonly DependencyProperty NoteProperty = DependencyProperty.Register(nameof(Note), typeof(string), typeof(StatTile), new PropertyMetadata(null, OnWordsChanged));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(double?), typeof(StatTile), new PropertyMetadata(null));
    public static readonly DependencyProperty IsLowProperty = DependencyProperty.Register(nameof(IsLow), typeof(bool), typeof(StatTile), new PropertyMetadata(false));

    public SymbolRegular Symbol
    {
        get => (SymbolRegular)GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Value
    {
        get => (string)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string? Note
    {
        get => (string?)GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    /// <summary>How full, 0 to 1: a bar under the number; null for a number that is no part of a whole.</summary>
    public double? Fill
    {
        get => (double?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>The bar in the color of a problem (a drive that is nearly full); the note says it in words.</summary>
    public bool IsLow
    {
        get => (bool)GetValue(IsLowProperty);
        set => SetValue(IsLowProperty, value);
    }

    private static void OnWordsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var tile = (StatTile)d;
        AutomationProperties.SetName(tile, $"{tile.Label.TrimEnd(':')}: {tile.Value}");
        AutomationProperties.SetHelpText(tile, tile.Note ?? "");
    }
}

/// <summary>One of a few ways to go on: a picture, what it is, one line on it and, at the end, a short fact ("3 of 8 on").</summary>
public class ChoiceTile : Button
{
    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(nameof(Symbol), typeof(SymbolRegular), typeof(ChoiceTile), new PropertyMetadata(SymbolRegular.Empty));
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(ChoiceTile), new PropertyMetadata("", OnWordsChanged));
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(ChoiceTile), new PropertyMetadata(null, OnWordsChanged));
    public static readonly DependencyProperty FactProperty = DependencyProperty.Register(nameof(Fact), typeof(string), typeof(ChoiceTile), new PropertyMetadata(null, OnWordsChanged));
    public static readonly DependencyProperty IsChosenProperty = DependencyProperty.Register(nameof(IsChosen), typeof(bool), typeof(ChoiceTile), new PropertyMetadata(false, OnWordsChanged));

    public SymbolRegular Symbol
    {
        get => (SymbolRegular)GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string? Fact
    {
        get => (string?)GetValue(FactProperty);
        set => SetValue(FactProperty, value);
    }

    /// <summary>The one that is open or chosen now: an accent frame, and screen readers hear it.</summary>
    public bool IsChosen
    {
        get => (bool)GetValue(IsChosenProperty);
        set => SetValue(IsChosenProperty, value);
    }

    private static void OnWordsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var tile = (ChoiceTile)d;
        AutomationProperties.SetName(tile, tile.Title);
        AutomationProperties.SetHelpText(tile, string.Join(". ", new[] { tile.IsChosen ? Services.Loc.Instance["Tile_Chosen"] : null, tile.Fact, tile.Text }.Where(t => !string.IsNullOrEmpty(t)).Select(t => t!.TrimEnd('.'))));
    }
}
