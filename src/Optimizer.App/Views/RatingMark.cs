using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Optimizer.App.Views;

/// <summary>
/// The rating of a tweak or check: its impact 0 to 5 as five bars and a word (<see cref="Services.ImpactNames"/>), the same
/// scale the website's rating board uses. A number alone did not say how far it goes. Filled bars are the rating; a disputed
/// rating (the evidence does not hold up) draws them pale and says so, and a list can be read down this one column. Nothing
/// is drawn for 0: most privacy and Explorer rows have no effect on the profile's goal and stay quiet.
/// </summary>
public sealed class RatingMark : StackPanel
{
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(int?), typeof(RatingMark), new PropertyMetadata(null, (d, _) => ((RatingMark)d).Update()));

    public static readonly DependencyProperty DisputedProperty =
        DependencyProperty.Register(nameof(Disputed), typeof(bool), typeof(RatingMark), new PropertyMetadata(false, (d, _) => ((RatingMark)d).Update()));

    public static readonly DependencyProperty KeepsPlaceProperty =
        DependencyProperty.Register(nameof(KeepsPlace), typeof(bool), typeof(RatingMark), new PropertyMetadata(true, (d, _) => ((RatingMark)d).Update()));

    /// <summary>Without a rating, keep the room (rows: the marks of a list stay in one column) or give it up (details pane).</summary>
    public bool KeepsPlace
    {
        get => (bool)GetValue(KeepsPlaceProperty);
        set => SetValue(KeepsPlaceProperty, value);
    }

    public static readonly DependencyProperty ShowsWordProperty =
        DependencyProperty.Register(nameof(ShowsWord), typeof(bool), typeof(RatingMark), new PropertyMetadata(true, (d, _) => ((RatingMark)d).Update()));

    /// <summary>The word after the bars: off where a text next to the mark already says it (details pane) and on a narrow page.</summary>
    public bool ShowsWord
    {
        get => (bool)GetValue(ShowsWordProperty);
        set => SetValue(ShowsWordProperty, value);
    }

    /// <summary>Impact 0 to 5; null or 0 draws nothing.</summary>
    public int? Value
    {
        get => (int?)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public bool Disputed
    {
        get => (bool)GetValue(DisputedProperty);
        set => SetValue(DisputedProperty, value);
    }

    private readonly TextBlock _word = new()
    {
        FontSize = 12,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(8, 0, 0, 1),
    };

    private readonly Border[] _bars = new Border[5];

    /// <summary>In the middle of its row as a default and not as a value of its own, which would win over what a template says.</summary>
    static RatingMark() => VerticalAlignmentProperty.OverrideMetadata(typeof(RatingMark), new FrameworkPropertyMetadata(VerticalAlignment.Center));

    public RatingMark()
    {
        Orientation = Orientation.Horizontal;
        // Screen readers get the words from the row (AutomationProperties.Name, "Impact: Noticeable (2 of 5)"); the parts are drawing.
        _word.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        for (var i = 0; i < _bars.Length; i++)
        {
            _bars[i] = new Border
            {
                Width = 5,
                Height = 12,
                CornerRadius = new CornerRadius(1.5),
                Margin = new Thickness(0, 0, i < _bars.Length - 1 ? 3 : 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Children.Add(_bars[i]);
        }
        Children.Add(_word);
        // The word follows a switch of the language.
        PropertyChangedEventManager.AddHandler(Services.Loc.Instance, OnLanguageChanged, "");
        Update();
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e) => Update();

    private void Update()
    {
        var value = Math.Clamp(Value ?? 0, 0, 5);
        Visibility = value > 0 ? Visibility.Visible : KeepsPlace ? Visibility.Hidden : Visibility.Collapsed;
        _word.Visibility = ShowsWord ? Visibility.Visible : Visibility.Collapsed;
        if (value > 0) _word.Text = Services.ImpactNames.Of(value, Disputed);
        for (var i = 0; i < _bars.Length; i++)
        {
            var bar = _bars[i];
            var on = i < value;
            // Theme brushes by key, so the mark follows a switch between light and dark.
            // The empty part of the scale is faint: the filled bars are what a list is read by.
            bar.SetResourceReference(Border.BackgroundProperty, on ? "AccentFillColorDefaultBrush" : "ControlAltFillColorQuarternaryBrush");
            bar.Opacity = on && Disputed ? 0.4 : 1;
        }
    }
}
