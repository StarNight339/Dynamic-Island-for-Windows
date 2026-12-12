using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland.Views.Parts;

/// <summary>
/// The standard compact layout: <see cref="Leading"/> (icon, art, 24×24) · <see cref="Label"/> · <see cref="Trailing"/>
/// (value, mini control). Height 36 and the <c>PadCompact</c> padding by default; empty slots take no space.
/// </summary>
public partial class CompactRow : UserControl
{
    public static readonly DependencyProperty LeadingProperty = DependencyProperty.Register(
        nameof(Leading), typeof(object), typeof(CompactRow), new PropertyMetadata(null, OnSlotChanged));

    /// <summary>Shown in a 24×24 area on the left.</summary>
    public object? Leading
    {
        get => GetValue(LeadingProperty);
        set => SetValue(LeadingProperty, value);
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

    public CompactRow() => InitializeComponent();

    private static void OnSlotChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((CompactRow)d).UpdateSlots();

    private void UpdateSlots()
    {
        Fill(LeadingPresenter, Leading);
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
