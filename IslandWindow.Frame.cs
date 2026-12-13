using System.Windows;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland;

public partial class IslandWindow
{
    // ---- Every frame -------------------------------------------------------------------------------------------

    /// <summary>Called every animation frame with the spring values.</summary>
    private void OnFrame()
    {
        var width = Math.Max(0, _width.Value);
        var height = Math.Max(0, _height.Value);
        var radius = Math.Min(Math.Max(0, _radius.Value), Math.Min(width, height) / 2); // the bottom corners
        var (shrink, pop, detach) = DotHide(ref width, ref height, ref radius);
        var attach = Math.Clamp(_attach.Value, 0, 1) * (1 - detach);
        var ear = EarCompact + (EarOpen - EarCompact) * Math.Clamp(_blend.Value, 0, 1);
        var top = NotchGeometry.TopAt(attach);
        ApplyWashFrame(); // first: it shows or hides the wash layer, which then gets this frame's outline

        // One outline for every layer of the container. The element spans the window's top down to the bottom of the
        // shape; the ears draw past its sides.
        var shape = NotchGeometry.Build(width, height, radius, attach, ear);
        foreach (var layer in (ReadOnlySpan<NotchLayer>)[Pill, PillTint, PillTexture, PillSheen])
        {
            if (layer.Visibility != Visibility.Visible) continue;
            layer.Width = width;
            layer.Height = top + height;
            if (layer == PillSheen)
            {
                layer.SetShape(shape, NotchGeometry.BuildRim(width, height, radius, attach, ear),
                    NotchGeometry.BuildTop(width, height, radius, attach, ear), 1 - attach);
            }
            else
            {
                layer.SetShape(shape);
            }
        }

        // Squash & stretch: the container stretches along the way it's growing, by how fast it grows (strain rate),
        // about the top edge so an attached notch stays on the screen edge. Only the container: the content is
        // clipped to the stretched shape but keeps its own proportions.
        var (sx, sy) = Motion.SquashStretch ? Squash(width, height) : (1.0, 1.0);
        PillSquash.ScaleX = sx;
        PillSquash.ScaleY = sy;
        var shapeW = width * sx;
        var shapeH = height * sy;
        var shapeR = radius * Math.Min(sx, sy);
        var shapeTop = top * sy;
        ContentDrop.Y = shapeTop;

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

        // Content sits centred under the capsule's top edge; clip it (and the morph ghost) to the body's current
        // shape, without the ears.
        var body = NotchGeometry.BuildBody(shapeW, shapeH, shapeR, attach);
        Host.Clip = CapsuleClip(body, double.IsNaN(Host.Width) ? shapeW : Host.Width, shapeW, top);
        if (Ghost.Visibility == Visibility.Visible) Ghost.Clip = CapsuleClip(body, Ghost.Width, shapeW, top);

        LayoutBubble(shapeW, shapeH, shapeR, shapeTop, attach);
        if (shrink > 0) // the bubble melts away while the capsule shrinks
        {
            var keep = 1 - SmoothStep(Math.Clamp(shrink * 2, 0, 1));
            Bubble.Opacity *= keep;
            Bridge.Opacity *= keep;
        }
        LayoutDot(top, height, pop);
    }

    /// <summary>0..1 → 0..1 with zero slope at both ends, so shape changes ease in and out instead of starting hard.</summary>
    private static double SmoothStep(double x) => x * x * (3 - 2 * x);

    /// <summary>Largest squash &amp; stretch strain: up to this much taller (and half of it wider), or the other way.</summary>
    internal const double MaxStrain = 0.045;

    private (double X, double Y) Squash(double width, double height)
    {
        if (width < 1 || height < 1) return (1, 1);
        var strain = Math.Clamp((_width.Velocity / width - _height.Velocity / height) * 0.008, -MaxStrain, MaxStrain);
        return (1 + strain * 0.5, 1 - strain);
    }

    /// <summary>
    /// <paramref name="body"/> (top edge at <paramref name="top"/>) moved into a content layer's coordinates: centred
    /// on a layer <paramref name="layerWidth"/> wide whose top is the body's top, plus the container's parallax.
    /// </summary>
    private Geometry CapsuleClip(Geometry body, double layerWidth, double width, double top)
    {
        var offsetX = (layerWidth - width) / 2 + PillParallax.X;
        var clip = new GeometryGroup { Children = { body }, Transform = new TranslateTransform(offsetX, PillParallax.Y - top) };
        clip.Freeze();
        return clip;
    }
}
