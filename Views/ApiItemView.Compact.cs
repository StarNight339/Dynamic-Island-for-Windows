using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DynamicIsland.Views;

/// <summary>The compact layout's slot contents, put into <c>CompactRoot</c> (a <c>CompactRow</c>).</summary>
public partial class ApiItemView
{
    // Slot 1
    internal readonly Border CompactBadge = new() { Width = 24, Height = 24, CornerRadius = new CornerRadius(12) };
    internal readonly TextBlock CompactGlyph = Styled(new TextBlock
    {
        FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    }, "Icon");
    internal readonly Emoji.Wpf.TextBlock CompactEmoji = new()
    {
        FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };

    // Slot 2: the text, or the wordmark in its place
    internal readonly Emoji.Wpf.TextBlock CompactTitle = Styled(new Emoji.Wpf.TextBlock
    {
        TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    }, "Text.BodyStrong");
    internal readonly Image CompactTitleImage = new()
    {
        Height = 16, MaxWidth = 160, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
    };

    // Slots 5 and 4: bar 60 / ring 26 / sliding bar, then the value
    internal readonly StackPanel CompactProgress = new()
    {
        Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
    };
    internal readonly ApiBar CompactBar = new() { Width = 60, Height = 5, VerticalAlignment = VerticalAlignment.Center };
    internal readonly ProgressRing CompactRing = new()
    {
        Width = 26, Height = 26, StrokeThickness = 3, VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };
    internal readonly IndeterminateBar CompactBusy = new()
    {
        Width = 60, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
    };
    internal readonly TextBlock CompactValue = Styled(new TextBlock
    {
        FontWeight = FontWeights.Bold, Margin = new Thickness(8, 0, 0, 0), MinWidth = 30, TextAlignment = TextAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
    }, "Text.BodyStrong");

    private void BuildCompact()
    {
        CompactBadge.Child = new Grid { Children = { CompactGlyph, CompactEmoji } };
        CompactProgress.Children.Add(CompactBar);
        CompactProgress.Children.Add(CompactRing);
        CompactProgress.Children.Add(CompactBusy);
        CompactProgress.Children.Add(CompactValue);

        CompactRoot.Leading = CompactBadge;
        CompactRoot.Label = new Grid { Children = { CompactTitle, CompactTitleImage } };
    }

    /// <summary>Applies a theme style by key (looked up when shown, so a missing style just leaves the defaults).</summary>
    private static T Styled<T>(T element, string styleKey) where T : FrameworkElement
    {
        element.SetResourceReference(StyleProperty, styleKey);
        return element;
    }
}
