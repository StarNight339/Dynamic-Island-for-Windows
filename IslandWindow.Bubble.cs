using System.Windows;
using System.Windows.Media;
using DynamicIsland.Core;
using DynamicIsland.Views;

namespace DynamicIsland;

public partial class IslandWindow
{
    // ---- Split & merge -----------------------------------------------------------------------------------------

    /// <summary>Splits the bubble off for <paramref name="activity"/>, or merges it back into the capsule (null).</summary>
    private void SetBubble(Activity? activity, double size)
    {
        var view = activity?.View;
        if (!ReferenceEquals(view, _bubbleView))
        {
            if (_bubbleView is not null) _bubbleView.BubbleChanged -= FillBubble;
            _bubbleView = view;
            if (view is not null)
            {
                view.BubbleChanged += FillBubble;
                FillBubble(); // a merging bubble keeps showing its last content until it's gone
            }
        }
        if (view is not null && Math.Abs(size - _bubbleSize) > 0.5 && _split.Value < 0.01)
        {
            _bubbleSize = size;
            Bubble.Width = Bubble.Height = size;
            Bubble.CornerRadius = new CornerRadius(size / 2);
        }
        _split.Target = view is null ? 0 : 1;
    }

    private void FillBubble()
    {
        if (_bubbleView?.Bubble is not { } info) return;
        if (info.Image is not null)
        {
            BubbleArt.Fill = new ImageBrush(info.Image) { Stretch = Stretch.UniformToFill };
            BubbleArt.Visibility = Visibility.Visible;
            BubbleIcon.Visibility = Visibility.Collapsed;
            WashBubble(_bubbleView.Accent);
            return;
        }
        BubbleArt.Visibility = Visibility.Collapsed;
        BubbleIcon.Visibility = Visibility.Visible;
        BubbleIcon.Text = info.Icon;
        if (BadgeFill.IsFluentGlyph(info.Icon))
        {
            BubbleIcon.SetResourceReference(StyleProperty, "Icon");
            BubbleIcon.ClearValue(System.Windows.Controls.TextBlock.FontFamilyProperty);
        }
        else
        {
            BubbleIcon.ClearValue(StyleProperty);
            BubbleIcon.FontFamily = new FontFamily("Segoe UI Symbol");
        }
        BubbleIcon.Foreground = info.Accent;
        WashBubble(_bubbleView.Accent);
    }

    /// <summary>
    /// Places the bubble and the gooey neck for the current split amount, and shifts the capsule sideways so the pair
    /// stays centred. The bubble hangs from the top edge beside the capsule (a few px down once attached, clear of
    /// the ear); the neck joins it to the capsule's rounded bottom-right corner.
    /// </summary>
    private void LayoutBubble(double pillWidth, double pillHeight, double pillRadius, double pillTop, double attach)
    {
        var split = _split.Value; // may overshoot past 1 with a bouncy spring
        var d = _bubbleSize;
        var gap = BubbleGap + EarCompact * attach; // attached, the ear takes up part of the gap
        var shift = -(gap + d) / 2 * split; // keep capsule + bubble centred as a pair
        MainShift.X = shift;

        if (split < 0.01)
        {
            Bubble.Visibility = Bridge.Visibility = Visibility.Collapsed;
            return;
        }
        Bubble.Visibility = Visibility.Visible;

        // Merged, the bubble hides under the capsule's right end; split, it sits a gap to its right.
        var pillRight = shift + pillWidth / 2;
        var centre = pillRight - d / 2 + (gap + d) * split;
        var scale = Math.Clamp(0.5 + 0.5 * split, 0.5, 1.1);
        var bubbleTop = pillTop + BubbleDrop * attach;
        BubbleShift.X = centre;
        BubbleShift.Y = bubbleTop;
        BubbleScale.ScaleX = BubbleScale.ScaleY = scale;
        Bubble.Opacity = Bridge.Opacity = Math.Clamp(split * 3, 0, 1);

        // Metaball between the capsule's rounded bottom-right corner and the bubble.
        var r1 = Math.Min(pillRadius, pillHeight / 2);
        DrawBridge(new Point(pillRight - r1, pillTop + pillHeight - r1), r1, new Point(centre, bubbleTop + d / 2),
            d / 2 * scale);
    }

    /// <summary>
    /// The gooey neck: as capsule and bubble come close, their outlines reach for each other and join like two drops
    /// of liquid; pulled apart, the neck thins and snaps (<see cref="Metaball"/>). Island coordinates, centre line x = 0.
    /// </summary>
    private void DrawBridge(Point c1, double r1, Point c2, double r2)
    {
        // Snaps once the outlines are 5 px apart: joined only while splitting / merging, separate at rest (8 px).
        if (Metaball.Between(c1, r1, c2, r2, reach: 1 + 5 / Math.Max(r2, 1)) is not { } m)
        {
            Bridge.Visibility = Visibility.Collapsed;
            return;
        }
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(m.P1, true, true);
            g.BezierTo(m.H1, m.H3, m.P3, true, true);
            g.LineTo(m.P4, true, true);
            g.BezierTo(m.H4, m.H2, m.P2, true, true);
        }
        geometry.Freeze();
        Bridge.Data = geometry;
        Bridge.Visibility = Visibility.Visible;
    }
}
