using System.Windows;
using System.Windows.Media;

namespace DynamicIsland;

public partial class IslandWindow
{
    // ---- Every frame -------------------------------------------------------------------------------------------

    /// <summary>Called every animation frame with the spring values.</summary>
    private void OnFrame()
    {
        var width = Math.Max(0, _width.Value);
        var height = Math.Max(0, _height.Value);
        var radius = Math.Min(Math.Max(0, _radius.Value), Math.Min(width, height) / 2);
        var (shrink, pop) = DotHide(ref width, ref height, ref radius);
        Pill.Width = width;
        Pill.Height = height;
        Pill.CornerRadius = new CornerRadius(radius);
        foreach (var overlay in (ReadOnlySpan<System.Windows.Controls.Border>)[PillTexture, PillSheen])
        {
            if (overlay.Visibility != Visibility.Visible) continue;
            overlay.Width = width;
            overlay.Height = height;
            overlay.CornerRadius = new CornerRadius(radius);
        }

        // Squash & stretch: the container stretches along the way it's growing, by how fast it grows (strain rate).
        // Only the container: the content is clipped to the stretched shape but keeps its own proportions.
        var (sx, sy) = Motion.SquashStretch ? Squash(width, height) : (1.0, 1.0);
        PillSquash.ScaleX = sx;
        PillSquash.ScaleY = sy;
        var shapeW = width * sx;
        var shapeH = height * sy;
        var shapeR = radius * Math.Min(sx, sy);

        // Parallax & tilt: the capsule moves a little, the content more and skewed, the sheen follows the light.
        var tx = _tiltX.Value;
        var ty = _tiltY.Value;
        PillParallax.X = tx * 1.5;
        PillParallax.Y = ty * 1;
        HostParallax.X = tx * 4;
        HostParallax.Y = ty * 2.5;
        if (!double.IsNaN(Host.Width) && !double.IsNaN(Host.Height))
        {
            HostSkew.CenterX = Host.Width / 2;
            HostSkew.CenterY = Host.Height / 2;
        }
        HostSkew.AngleY = tx * 1.2;
        HostSkew.AngleX = -ty * 0.8;
        SheenBrush.StartPoint = new Point(0.5 - 0.5 * tx, -0.25 * ty);
        SheenBrush.EndPoint = new Point(0.5 + 0.5 * tx, 1 - 0.25 * ty);
        RimBrush.StartPoint = new Point(-0.2 * tx, -0.2 * ty); // the rim's light swings with the tilt
        RimBrush.EndPoint = new Point(1 - 0.2 * tx, 1 - 0.2 * ty);

        HostScale.ScaleX = HostScale.ScaleY = _pop.Value;
        // Hiding: the content fades out first, before the capsule has shrunk much (and comes back last on show).
        HostInner.Opacity = Math.Clamp(_fade.Value, 0, 1) * (1 - SmoothStep(Math.Clamp(shrink / 0.4, 0, 1)));
        _shown?.Blend(_blend.Value, _blend.IsSettled);
        ApplyMorph();

        // Content sits centred above the capsule; clip it (and the morph ghost) to the container's current shape.
        Host.Clip = CapsuleClip(double.IsNaN(Host.Width) ? shapeW : Host.Width, shapeW, shapeH, shapeR);
        if (Ghost.Visibility == Visibility.Visible) Ghost.Clip = CapsuleClip(Ghost.Width, shapeW, shapeH, shapeR);

        LayoutBubble(shapeW, shapeH, shapeR);
        if (shrink > 0) // the bubble melts away while the capsule shrinks
        {
            var keep = 1 - SmoothStep(Math.Clamp(shrink * 2, 0, 1));
            Bubble.Opacity *= keep;
            Bridge.Opacity *= keep;
        }
        LayoutDot(height, pop);
    }

    /// <summary>0..1 → 0..1 with zero slope at both ends, so shape changes ease in and out instead of starting hard.</summary>
    private static double SmoothStep(double x) => x * x * (3 - 2 * x);

    private (double X, double Y) Squash(double width, double height)
    {
        if (width < 1 || height < 1) return (1, 1);
        var strain = Math.Clamp((_width.Velocity / width - _height.Velocity / height) * 0.008, -0.045, 0.045);
        return (1 + strain * 0.5, 1 - strain);
    }

    private Geometry CapsuleClip(double layerWidth, double width, double height, double radius)
    {
        var offsetX = (layerWidth - width) / 2 + PillParallax.X;
        return new RectangleGeometry(new Rect(offsetX, PillParallax.Y, width, height), radius, radius);
    }
}
