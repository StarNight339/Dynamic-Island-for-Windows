using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland.Views.Parts;

/// <summary>
/// The standard header of an open island: <see cref="Badge"/> (48×48: art, icon tile) · <see cref="Title"/> over
/// <see cref="Subtitle"/> · <see cref="Trailing"/>; 14 px after the badge, 8 before trailing. An empty title or
/// subtitle takes no line at all (so a subtitle-only header has no gap above it); the subtitle wraps to two lines at
/// most. Empty badge / trailing slots collapse along with their gaps.
/// </summary>
/// <remarks>Built in code rather than XAML, so slot content can carry its own x:Name (see <see cref="CompactRow"/>).</remarks>
public class ExpandedHeader : UserControl
{
    public static readonly DependencyProperty BadgeProperty = DependencyProperty.Register(
        nameof(Badge), typeof(object), typeof(ExpandedHeader),
        new PropertyMetadata(null, (d, e) => CompactRow.Fill(((ExpandedHeader)d).BadgePresenter, e.NewValue)));

    /// <summary>Shown in a 48×48 area on the left.</summary>
    public object? Badge
    {
        get => GetValue(BadgeProperty);
        set => SetValue(BadgeProperty, value);
    }

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(ExpandedHeader),
        new PropertyMetadata("", (d, e) => Show(((ExpandedHeader)d).TitleText, (string?)e.NewValue)));

    /// <summary>One line in <c>Text.Headline</c>; collapsed when empty.</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(string), typeof(ExpandedHeader),
        new PropertyMetadata("", (d, e) => Show(((ExpandedHeader)d).SubtitleText, (string?)e.NewValue)));

    /// <summary>Up to two lines in <c>Text.Body</c>, secondary colour; collapsed when empty.</summary>
    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public static readonly DependencyProperty TrailingProperty = DependencyProperty.Register(
        nameof(Trailing), typeof(object), typeof(ExpandedHeader),
        new PropertyMetadata(null, (d, e) => CompactRow.Fill(((ExpandedHeader)d).TrailingPresenter, e.NewValue)));

    /// <summary>Right side, sized to its content (a close button, a chip…).</summary>
    public object? Trailing
    {
        get => GetValue(TrailingProperty);
        set => SetValue(TrailingProperty, value);
    }

    // The slots (internal for tests).
    internal readonly ContentPresenter BadgePresenter = new()
    {
        Width = 48,
        Height = 48,
        Margin = new Thickness(0, 0, 14, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };

    internal readonly TextBlock TitleText = new()
    {
        TextWrapping = TextWrapping.NoWrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Visibility = Visibility.Collapsed,
    };

    /// <summary>At most two lines: a fixed line height and a max height of two of them, trimmed with an ellipsis.</summary>
    internal readonly TextBlock SubtitleText = new()
    {
        Margin = new Thickness(0, 2, 0, 0),
        TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        LineHeight = 17,
        MaxHeight = 34,
        Visibility = Visibility.Collapsed,
    };

    internal readonly ContentPresenter TrailingPresenter = new()
    {
        Margin = new Thickness(8, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };

    public ExpandedHeader()
    {
        TitleText.SetResourceReference(StyleProperty, "Text.Headline");
        SubtitleText.SetResourceReference(StyleProperty, "Text.Body");
        SubtitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { TitleText, SubtitleText } };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(text, 1);
        Grid.SetColumn(TrailingPresenter, 2);
        grid.Children.Add(BadgePresenter);
        grid.Children.Add(text);
        grid.Children.Add(TrailingPresenter);
        base.Content = grid;
    }

    /// <summary>Shows <paramref name="text"/>, or collapses the line when it's empty so it leaves no gap.</summary>
    private static void Show(TextBlock line, string? text)
    {
        line.Text = text ?? "";
        line.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
}
