using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.Core;

/// <summary>
/// The island's outline, from a floating capsule (<c>attach</c> 0) to a notch hanging from the top of the screen
/// (<c>attach</c> 1). Island coordinates: the body spans x 0..width (centred on width / 2 like the capsule), y from
/// <see cref="TopAt"/> down by height. As attach grows:
/// <list type="bullet">
/// <item>the top moves from <see cref="FloatGap"/> up to 0 (flush with the screen edge);</item>
/// <item>the top corners go from the bottom radius (a capsule) to square;</item>
/// <item>concave "ears" of radius earRadius × attach flare out of the top edge beyond the width, so the body seems to
/// pour out of the edge. Each ear is a fillet tangent to the top edge and to the rounded top corner (or the side,
/// once the corner is smaller than the ear), so the outline stays smooth all the way.</item>
/// </list>
/// Pure and frozen, so it can be built every frame and shared by every layer.
/// </summary>
public static class NotchGeometry
{
    /// <summary>The floating capsule's gap under the screen edge.</summary>
    public const double FloatGap = 6;

    /// <summary>Where the top edge is for <paramref name="attach"/> (0 = floating, 1 = on the screen edge).</summary>
    public static double TopAt(double attach) => FloatGap * (1 - Math.Clamp(attach, 0, 1));

    /// <summary>The whole notch, ears included: what's filled.</summary>
    public static PathGeometry Build(double width, double height, double bottomRadius, double attach, double earRadius) =>
        Freeze(Outline(Measure(width, height, bottomRadius, attach, earRadius), closed: true, top: true));

    /// <summary>The body without ears, for clipping content (nothing should draw into the ears).</summary>
    public static PathGeometry BuildBody(double width, double height, double bottomRadius, double attach) =>
        Build(width, height, bottomRadius, attach, 0);

    /// <summary>
    /// The outline minus its top edge, as one open figure (ears, sides, bottom): the glass rim, which mustn't draw a
    /// line along the screen edge.
    /// </summary>
    public static PathGeometry BuildRim(double width, double height, double bottomRadius, double attach, double earRadius) =>
        Freeze(Outline(Measure(width, height, bottomRadius, attach, earRadius), closed: false, top: false));

    /// <summary>Just the top edge between the ears (drawn with the rim on a floating capsule, faded out as it attaches).</summary>
    public static PathGeometry BuildTop(double width, double height, double bottomRadius, double attach, double earRadius)
    {
        var s = Measure(width, height, bottomRadius, attach, earRadius);
        var figure = new PathFigure { StartPoint = new Point(s.TopLeftX, s.Top), IsClosed = false, IsFilled = false };
        figure.Segments.Add(new LineSegment(new Point(s.Width - s.TopLeftX, s.Top), true));
        return Freeze(new PathGeometry([figure]));
    }

    /// <summary>The resolved shape: every radius clamped so the pieces fit.</summary>
    internal readonly record struct Shape(double Width, double Height, double Top, double TopRadius, double Bottom,
        double Ear)
    {
        /// <summary>The ear meets the rounded top corner (true) or the straight side below it (false).</summary>
        public bool EarOnCorner => Ear <= TopRadius;

        /// <summary>Where the ear fillet's centre is (left side; the right side mirrors it).</summary>
        public double EarCentreX => EarOnCorner ? TopRadius - 2 * Math.Sqrt(Ear * TopRadius) : -Ear;

        /// <summary>Left end of the top edge.</summary>
        public double TopLeftX => Ear > 0 ? EarCentreX : TopRadius;

        /// <summary>Where the straight left side starts, from the top.</summary>
        public double SideTop => Top + Math.Max(TopRadius, Ear);
    }

    internal static Shape Measure(double width, double height, double bottomRadius, double attach, double earRadius)
    {
        var w = Math.Max(0, Finite(width));
        var h = Math.Max(0, Finite(height));
        var a = Math.Clamp(Finite(attach), 0, 1);
        var limit = Math.Min(w, h) / 2;
        var bottom = Math.Clamp(Finite(bottomRadius), 0, limit);
        // Floating, the top corners match the bottom ones (a capsule when that's height / 2); attached, they're square.
        var top = bottom * (1 - a);
        // The ear runs down the side, so it must end above the bottom corner.
        var ear = Math.Clamp(Finite(earRadius) * a, 0, Math.Max(0, h - bottom));
        return new Shape(w, h, TopAt(a), top, bottom, ear);
    }

    private static double Finite(double v) => double.IsFinite(v) ? v : 0;

    /// <summary>
    /// Clockwise from the top edge's left end: top edge, right ear / corner, right side, bottom, left side, left
    /// corner / ear. Without the top edge, the figure starts at its right end instead and stays open.
    /// </summary>
    private static PathGeometry Outline(Shape s, bool closed, bool top)
    {
        var w = s.Width;
        var y0 = s.Top;
        var r = s.TopRadius;
        var e = s.Ear;
        var b = s.Bottom;
        var fx = s.TopLeftX;

        var figure = new PathFigure
        {
            StartPoint = new Point(top ? fx : w - fx, y0),
            IsClosed = closed,
            IsFilled = closed,
        };
        var seg = figure.Segments;
        if (top) Line(seg, new Point(w - fx, y0));

        // Right top: ear fillet, then the rest of the rounded corner.
        if (e > 0)
        {
            if (s.EarOnCorner)
            {
                var t = CornerTangent(new Point(w - s.EarCentreX, y0 + e), new Point(w - r, y0 + r), e, r);
                Arc(seg, t, e, SweepDirection.Counterclockwise);
                Arc(seg, new Point(w, y0 + r), r, SweepDirection.Clockwise);
            }
            else
            {
                Arc(seg, new Point(w, y0 + e), e, SweepDirection.Counterclockwise);
            }
        }
        else if (r > 0)
        {
            Arc(seg, new Point(w, y0 + r), r, SweepDirection.Clockwise);
        }

        // Right side, bottom corners, left side.
        Line(seg, new Point(w, y0 + s.Height - b));
        if (b > 0) Arc(seg, new Point(w - b, y0 + s.Height), b, SweepDirection.Clockwise);
        Line(seg, new Point(b, y0 + s.Height));
        if (b > 0) Arc(seg, new Point(0, y0 + s.Height - b), b, SweepDirection.Clockwise);
        Line(seg, new Point(0, s.SideTop));

        // Left top: the rounded corner, then the ear fillet up to the top edge.
        if (e > 0)
        {
            if (s.EarOnCorner)
            {
                var t = CornerTangent(new Point(s.EarCentreX, y0 + e), new Point(r, y0 + r), e, r);
                Arc(seg, t, r, SweepDirection.Clockwise);
                Arc(seg, new Point(fx, y0), e, SweepDirection.Counterclockwise);
            }
            else
            {
                Arc(seg, new Point(-e, y0), e, SweepDirection.Counterclockwise);
            }
        }
        else if (r > 0)
        {
            Arc(seg, new Point(r, y0), r, SweepDirection.Clockwise);
        }

        return new PathGeometry([figure]);
    }

    /// <summary>Where the ear fillet (centre <paramref name="ear"/>) touches the corner circle (centre <paramref name="corner"/>).</summary>
    private static Point CornerTangent(Point ear, Point corner, double earRadius, double cornerRadius)
    {
        var k = cornerRadius / (earRadius + cornerRadius);
        return new Point(corner.X + (ear.X - corner.X) * k, corner.Y + (ear.Y - corner.Y) * k);
    }

    private static void Line(PathSegmentCollection segments, Point to) => segments.Add(new LineSegment(to, true));

    private static void Arc(PathSegmentCollection segments, Point to, double radius, SweepDirection sweep) =>
        segments.Add(new ArcSegment(to, new Size(radius, radius), 0, false, sweep, true));

    private static PathGeometry Freeze(PathGeometry geometry)
    {
        geometry.Freeze();
        return geometry;
    }
}
