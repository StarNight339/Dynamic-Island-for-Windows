using System.Windows;

namespace DynamicIsland.Core;

/// <summary>
/// The gooey connector between two circles, like two drops of liquid reaching for each other: the outline runs
/// tangent off one circle, along two cubic curves, onto the other. Returns null when they're too far apart to touch
/// (or one sits inside the other). Path: <see cref="P1"/> → (H1, H3) → <see cref="P3"/>, line to <see cref="P4"/>,
/// → (H4, H2) → <see cref="P2"/>, close; the circles themselves are drawn separately.
/// </summary>
public sealed record Metaball(Point P1, Point H1, Point H3, Point P3, Point P4, Point H4, Point H2, Point P2)
{
    /// <param name="spread">0..1: how far around each circle the neck attaches (0.5 looks like liquid).</param>
    /// <param name="handleSize">Curve tension.</param>
    /// <param name="reach">Snaps once the centres are further than r1 + reach·r2 apart.</param>
    public static Metaball? Between(Point c1, double r1, Point c2, double r2,
        double spread = 0.5, double handleSize = 2.4, double reach = 2.5)
    {
        var d = (c2 - c1).Length;
        if (r1 <= 0 || r2 <= 0 || d > r1 + r2 * reach || d <= Math.Abs(r1 - r2)) return null;

        // Overlapping circles: start from where their outlines cross.
        double u1 = 0, u2 = 0;
        if (d < r1 + r2)
        {
            u1 = Math.Acos(Math.Clamp((r1 * r1 + d * d - r2 * r2) / (2 * r1 * d), -1, 1));
            u2 = Math.Acos(Math.Clamp((r2 * r2 + d * d - r1 * r1) / (2 * r2 * d), -1, 1));
        }

        var between = Math.Atan2(c2.Y - c1.Y, c2.X - c1.X);
        var maxSpread = Math.Acos(Math.Clamp((r1 - r2) / d, -1, 1));
        var a1 = between + u1 + (maxSpread - u1) * spread;
        var a2 = between - u1 - (maxSpread - u1) * spread;
        var a3 = between + Math.PI - u2 - (Math.PI - u2 - maxSpread) * spread;
        var a4 = between - Math.PI + u2 + (Math.PI - u2 - maxSpread) * spread;

        var p1 = On(c1, a1, r1);
        var p2 = On(c1, a2, r1);
        var p3 = On(c2, a3, r2);
        var p4 = On(c2, a4, r2);

        // Handles shrink as the circles close in, so the neck rounds off instead of bulging.
        var total = r1 + r2;
        var handle = Math.Min(spread * handleSize, (p3 - p1).Length / total) * Math.Min(1, d * 2 / total);
        var h1 = On(p1, a1 - Math.PI / 2, r1 * handle);
        var h2 = On(p2, a2 + Math.PI / 2, r1 * handle);
        var h3 = On(p3, a3 + Math.PI / 2, r2 * handle);
        var h4 = On(p4, a4 - Math.PI / 2, r2 * handle);
        return new Metaball(p1, h1, h3, p3, p4, h4, h2, p2);
    }

    private static Point On(Point c, double angle, double r) => new(c.X + r * Math.Cos(angle), c.Y + r * Math.Sin(angle));
}
