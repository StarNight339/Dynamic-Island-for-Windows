using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland.Views.Parts;

/// <summary>
/// The standard header of an open island: <see cref="Badge"/> (48×48: art, icon tile) · <see cref="Title"/> over
/// <see cref="Subtitle"/> · <see cref="Trailing"/>. An empty title or subtitle takes no line at all (so a
/// subtitle-only header has no gap above it); the subtitle wraps to two lines at most. Empty badge / trailing slots
/// collapse along with their gaps.
/// </summary>
public partial class ExpandedHeader : UserControl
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
        new PropertyMetadata("", OnTitleChanged));

    /// <summary>One line in <c>Text.Headline</c>.</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(string), typeof(ExpandedHeader), new PropertyMetadata("", OnSubtitleChanged));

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

    public ExpandedHeader() => InitializeComponent();

    /// <summary>An empty title takes no line, so a subtitle-only header doesn't leave a gap above it.</summary>
    private static void OnTitleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var header = (ExpandedHeader)d;
        var text = (string?)e.NewValue ?? "";
        header.TitleText.Text = text;
        header.TitleText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void OnSubtitleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var header = (ExpandedHeader)d;
        var text = (string?)e.NewValue ?? "";
        header.SubtitleText.Text = text;
        header.SubtitleText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
}
