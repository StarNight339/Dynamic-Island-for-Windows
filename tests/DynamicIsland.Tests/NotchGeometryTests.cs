using System.Windows;
using System.Windows.Media;
using DynamicIsland.Core;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class NotchGeometryTests
{
    private const double Tolerance = 0.01;

    private static void AssertRect(Rect expected, Rect actual)
    {
        Assert.Equal(expected.Left, actual.Left, Tolerance);
        Assert.Equal(expected.Top, actual.Top, Tolerance);
        Assert.Equal(expected.Right, actual.Right, Tolerance);
        Assert.Equal(expected.Bottom, actual.Bottom, Tolerance);
    }

    [Fact]
    public void Floating_is_todays_capsule_under_the_gap()
    {
        var notch = NotchGeometry.Build(300, 36, 18, attach: 0, earRadius: 10);
        var capsule = new RectangleGeometry(new Rect(0, NotchGeometry.FloatGap, 300, 36), 18, 18);
        AssertRect(capsule.Bounds, notch.Bounds);
        Assert.True(notch.IsFrozen);

        // Same area as the rounded rectangle: no ears, round ends.
        Assert.Equal(capsule.GetArea(), notch.GetArea(0.001, ToleranceType.Absolute), 0);
        Assert.True(notch.FillContains(new Point(150, NotchGeometry.FloatGap + 1)));
        Assert.False(notch.FillContains(new Point(1, NotchGeometry.FloatGap + 1))); // rounded corner
    }

    [Fact]
    public void Attached_is_flush_with_the_top_and_flares_into_ears()
    {
        var notch = NotchGeometry.Build(400, 150, 28, attach: 1, earRadius: 18);
        AssertRect(new Rect(-18, 0, 400 + 36, 150), notch.Bounds);

        Assert.True(notch.FillContains(new Point(0.5, 0.5)));       // square top corner
        Assert.True(notch.FillContains(new Point(-17, 0.2)));       // ear tip along the edge
        Assert.False(notch.FillContains(new Point(-17, 17)));       // the ear is concave
        Assert.False(notch.FillContains(new Point(1, 149)));        // rounded bottom corner
        Assert.True(notch.FillContains(new Point(200, 149)));
    }

    [Fact]
    public void Ears_only_appear_once_attached()
    {
        var floating = NotchGeometry.Build(300, 36, 18, 0, 10);
        var half = NotchGeometry.Build(300, 36, 18, 0.5, 10);
        var attached = NotchGeometry.Build(300, 36, 18, 1, 10);

        Assert.Equal(0, floating.Bounds.Left, Tolerance);
        Assert.True(half.Bounds.Left < 0 || half.Bounds.Width >= 300);
        Assert.Equal(-10, attached.Bounds.Left, Tolerance);
        Assert.Equal(NotchGeometry.FloatGap / 2, half.Bounds.Top, Tolerance);

        // The body (for clipping content) never has ears.
        AssertRect(new Rect(0, 0, 300, 36), NotchGeometry.BuildBody(300, 36, 18, 1).Bounds);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.3)]
    [InlineData(0.64)]
    [InlineData(1)]
    public void Is_symmetric_about_the_centre(double attach)
    {
        var notch = NotchGeometry.Build(320, 36, 18, attach, 10);
        var b = notch.Bounds;
        Assert.Equal(160, (b.Left + b.Right) / 2, Tolerance);

        var mirror = notch.Clone();
        mirror.Transform = new MatrixTransform(-1, 0, 0, 1, 320, 0);
        var overlap = Geometry.Combine(notch, mirror, GeometryCombineMode.Xor, null);
        Assert.True(overlap.GetArea() < 0.5, $"asymmetric by {overlap.GetArea()} px²");
    }

    [Fact]
    public void Radii_are_clamped_when_the_island_is_small()
    {
        // A 10 px dot asked for a 28 px bottom and 18 px ears: everything shrinks to fit inside it.
        var s = NotchGeometry.Measure(10, 10, 28, 1, 18);
        Assert.Equal(5, s.Bottom);
        Assert.Equal(5, s.Ear);
        var dot = NotchGeometry.Build(10, 10, 28, 0, 18);
        AssertRect(new Rect(0, NotchGeometry.FloatGap, 10, 10), dot.Bounds);
        Assert.Equal(Math.PI * 25, dot.GetArea(0.001, ToleranceType.Absolute), 0);

        // Nonsense in, something sane out.
        Assert.True(NotchGeometry.Build(double.NaN, -5, double.PositiveInfinity, 3, -1).Bounds.Width <= 0.01);
    }

    [Fact]
    public void Outline_is_continuous_when_the_ear_outgrows_the_corner()
    {
        // At the hand-over (ear radius = top corner radius) both constructions agree, so there's no jump.
        const double height = 36, ear = 10;
        var handover = (height / 2) / (height / 2 + ear); // attach where 18 (1 - a) = 10 a
        var before = NotchGeometry.Build(300, height, height / 2, handover - 0.0005, ear);
        var after = NotchGeometry.Build(300, height, height / 2, handover + 0.0005, ear);
        Assert.Equal(before.GetArea(), after.GetArea(), 0);
        Assert.Equal(before.Bounds.Left, after.Bounds.Left, 0.05);
    }

    [Fact]
    public void Rim_leaves_out_the_top_edge()
    {
        var rim = NotchGeometry.BuildRim(300, 36, 18, 1, 10);
        Assert.False(rim.Figures[0].IsClosed);
        Assert.Equal(new Point(310, 0), rim.Figures[0].StartPoint);
        var top = NotchGeometry.BuildTop(300, 36, 18, 1, 10);
        Assert.Equal(new Point(-10, 0), top.Figures[0].StartPoint);
        AssertRect(new Rect(-10, 0, 320, 0), top.Bounds);
    }
}
