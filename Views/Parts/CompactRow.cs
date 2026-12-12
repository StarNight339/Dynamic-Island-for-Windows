using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DynamicIsland.Views.Parts;

/// <summary>
/// The standard compact layout: <see cref="Leading"/> (icon, art, 24×24) · <see cref="Label"/> · <see cref="Trailing"/>
/// (value, mini control), 8 px apart. Height 36 and the <c>PadCompact</c> padding by default; empty slots collapse
/// along with their gap.
/// </summary>
/// <remarks>
/// Built in code rather than XAML, so the content a view puts in the slots can carry its own x:Name (WPF refuses
/// names inside a XAML-defined UserControl).
/// </remarks>
public class CompactRow : UserControl
{
    public static readonly DependencyProperty LeadingProperty = DependencyProperty.Register(
        nameof(Leading), typeof(object), typeof(CompactRow), new PropertyMetadata(null, OnSlotChanged));

    /// <summary>
    /// Shown in a 24×24 area on the left. A string is a glyph: drawn centred in the icon font (Segoe Fluent Icons) at
    /// 16 px, in <see cref="LeadingBrush"/>; an emoji or other text falls back to a font that has it.
    /// </summary>
    public object? Leading
    {
        get => GetValue(LeadingProperty);
        set => SetValue(LeadingProperty, value);
    }

    public static readonly DependencyProperty LeadingBrushProperty = DependencyProperty.Register(
        nameof(LeadingBrush), typeof(Brush), typeof(CompactRow), new PropertyMetadata(null, OnSlotChanged));

    /// <summary>Colour of a string <see cref="Leading"/> glyph (an accent); null = the row's text colour.</summary>
    public Brush? LeadingBrush
    {
        get => (Brush?)GetValue(LeadingBrushProperty);
        set => SetValue(LeadingBrushProperty, value);
    }

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(object), typeof(CompactRow), new PropertyMetadata(null, OnSlotChanged));

    /// <summary>Fills the middle. A string is shown in one line in <c>Text.BodyStrong</c>, with an ellipsis.</summary>
    public object? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public static readonly DependencyProperty TrailingProperty = DependencyProperty.Register(
        nameof(Trailing), typeof(object), typeof(CompactRow), new PropertyMetadata(null, OnSlotChanged));

    /// <summary>Right side, sized to its content.</summary>
    public object? Trailing
    {
        get => GetValue(TrailingProperty);
        set => SetValue(TrailingProperty, value);
    }

    // The slots (internal for tests).
    internal readonly TextBlock LeadingText = new()
    {
        Width = 24,
        Height = 24,
        Margin = new Thickness(0, 0, 8, 0),
        FontSize = 16,
        TextAlignment = TextAlignment.Center,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        LineHeight = 24,
        TextTrimming = TextTrimming.None,
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };

    internal readonly ContentPresenter LeadingPresenter = new()
    {
        Width = 24,
        Height = 24,
        Margin = new Thickness(0, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };

    /// <summary>A string label shows here (styled); anything else in <see cref="LabelPresenter"/>.</summary>
    internal readonly TextBlock LabelText = new()
    {
        TextWrapping = TextWrapping.NoWrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };

    internal readonly ContentPresenter LabelPresenter = new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };

    internal readonly ContentPresenter TrailingPresenter = new()
    {
        Margin = new Thickness(8, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed,
    };

    public CompactRow()
    {
        Height = 36;
        SetResourceReference(PaddingProperty, "PadCompact");
        LeadingText.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        LabelText.SetResourceReference(StyleProperty, "Text.BodyStrong");

        var grid = new Grid { VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(LabelText, 1);
        Grid.SetColumn(LabelPresenter, 1);
        Grid.SetColumn(TrailingPresenter, 2);
        foreach (var part in (UIElement[])[LeadingText, LeadingPresenter, LabelText, LabelPresenter, TrailingPresenter])
            grid.Children.Add(part);
        base.Content = grid;
    }

    private static void OnSlotChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((CompactRow)d).UpdateSlots();

    private void UpdateSlots()
    {
        if (Leading is string glyph)
        {
            LeadingText.Text = glyph;
            LeadingText.Visibility = Visibility.Visible;
            if (LeadingBrush is { } brush) LeadingText.Foreground = brush;
            else LeadingText.ClearValue(TextBlock.ForegroundProperty);
            Fill(LeadingPresenter, null);
        }
        else
        {
            LeadingText.Text = "";
            LeadingText.Visibility = Visibility.Collapsed;
            Fill(LeadingPresenter, Leading);
        }
        Fill(TrailingPresenter, Trailing);

        if (Label is string text)
        {
            LabelText.Text = text;
            LabelText.Visibility = Visibility.Visible;
            Fill(LabelPresenter, null);
        }
        else
        {
            LabelText.Text = "";
            LabelText.Visibility = Visibility.Collapsed;
            Fill(LabelPresenter, Label);
        }
    }

    /// <summary>Puts <paramref name="content"/> in the slot, or collapses it (and its margin) when there is none.</summary>
    internal static void Fill(ContentPresenter slot, object? content)
    {
        slot.Content = content;
        slot.Visibility = content is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
