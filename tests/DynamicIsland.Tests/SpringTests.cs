using System.Windows;
using DynamicIsland.Core;
using DynamicIsland.Core.Settings;
using Xunit;

namespace DynamicIsland.Tests;

public class SpringTests
{
    /// <summary>Steps at 144 Hz until settled (or 10 s), returning the peak value and the time taken.</summary>
    private static (double Peak, double Seconds) Run(Spring spring)
    {
        var peak = spring.Value;
        var t = 0.0;
        while (!spring.IsSettled && t < 10)
        {
            spring.Step(1.0 / 144);
            t += 1.0 / 144;
            peak = Math.Max(peak, spring.Value);
        }
        return (peak, t);
    }

    [Fact]
    public void Default_settings_are_the_original_spring()
    {
        var p = SpringParams.FromSettings(new MotionSettings());
        Assert.Equal(SpringParams.Default, p);
        Assert.Equal(1, p.Mass);
        Assert.Equal(320, p.Stiffness);
        Assert.InRange(p.DampingRatio, 0.71, 0.74); // the island's original feel
    }

    [Fact]
    public void Settings_are_clamped() =>
        AssertClamped();

    private static void AssertClamped()
    {
        var p = SpringParams.FromSettings(new MotionSettings { Mass = 999, Stiffness = 0, Damping = -4 });
        Assert.Equal((3.0, 100.0), (p.Mass, p.Stiffness));
        Assert.Equal(SpringParams.MinDampingRatio, p.DampingRatio, 6); // too loose to settle: raised to the floor
    }

    [Fact]
    public void WithStiffness_keeps_the_bounce()
    {
        var p = SpringParams.Default;
        Assert.Equal(p.DampingRatio, p.WithStiffness(0.5).DampingRatio, 6);
        Assert.Equal(1, p.Critical().DampingRatio, 6);
    }

    [Theory]
    [InlineData(50, 320, 26)]
    [InlineData(100, 320, 26)]
    [InlineData(300, 100, 5)]
    [InlineData(100, 600, 60)]
    public void Every_setting_settles_on_target(int mass, int stiffness, int damping)
    {
        var spring = new Spring(100, SpringParams.FromSettings(new MotionSettings { Mass = mass, Stiffness = stiffness, Damping = damping }));
        spring.Target = 400;
        Run(spring);
        Assert.True(spring.IsSettled);
        Assert.Equal(400, spring.Value);
        Assert.Equal(0, spring.Velocity);
    }

    [Fact]
    public void Heavier_carries_more_momentum()
    {
        var light = new Spring(0, new SpringParams(1, 320, 26)) { Target = 100 };
        var heavy = new Spring(0, new SpringParams(2.5, 320, 26)) { Target = 100 };
        var (lightPeak, lightTime) = Run(light);
        var (heavyPeak, heavyTime) = Run(heavy);
        Assert.True(heavyPeak > lightPeak); // swings further
        Assert.True(heavyTime > lightTime); // and takes longer to settle
    }

    [Fact]
    public void Critically_damped_never_overshoots()
    {
        var spring = new Spring(0, SpringParams.Default.Critical()) { Target = 100 };
        Assert.True(Run(spring).Peak <= 100.0001);
    }

    [Fact]
    public void Launch_from_rest_takes_off_fast_and_still_settles()
    {
        var plain = new Spring(0, SpringParams.Default.Critical());
        var launched = new Spring(0, SpringParams.Default.Critical());
        plain.Retarget(300);
        launched.Retarget(300, launch: 0.6);
        Assert.Equal(0, plain.Velocity);
        Assert.Equal(300 * 0.6 * Math.Sqrt(320), launched.Velocity, 6);

        plain.Step(0.05);
        launched.Step(0.05);
        Assert.True(launched.Value > plain.Value * 1.5); // snappy start

        Run(launched);
        Assert.Equal(300, launched.Value); // smooth settle, exactly on target
    }

    [Fact]
    public void Heavier_launches_slower() // the same impulse moves more mass less
    {
        var light = new Spring(0, new SpringParams(1, 320, 26));
        var heavy = new Spring(0, new SpringParams(2, 320, 26));
        light.Retarget(100, 0.6);
        heavy.Retarget(100, 0.6);
        Assert.Equal(light.Velocity / Math.Sqrt(2), heavy.Velocity, 6); // ω = √(k/m)
    }

    [Fact]
    public void Redirect_mid_flight_keeps_momentum()
    {
        var spring = new Spring(0);
        spring.Retarget(300, launch: 0.6);
        for (var i = 0; i < 10; i++) spring.Step(1.0 / 144);
        var value = spring.Value;
        var velocity = spring.Velocity;
        Assert.True(velocity > 0);

        spring.Retarget(0, launch: 0.6); // the user changes their mind halfway
        Assert.Equal(value, spring.Value); // no jump back
        Assert.Equal(velocity, spring.Velocity); // no extra kick, no reset: momentum carries on
        spring.Step(1.0 / 144);
        Assert.True(spring.Value > value); // still moving out for a momentâ¦
        Run(spring);
        Assert.Equal(0, spring.Value); // â¦then pulled back home
    }

    [Fact]
    public void Small_tolerance_springs_settle_precisely()
    {
        var spring = new Spring(0.88, tolerance: 0.0005) { Target = 1 };
        Run(spring);
        Assert.True(spring.IsSettled);
        Assert.Equal(1, spring.Value);
    }
}

public class MetaballTests
{
    [Fact]
    public void Far_apart_circles_do_not_connect() =>
        Assert.Null(Metaball.Between(new Point(0, 0), 18, new Point(200, 0), 18));

    [Fact]
    public void Circle_inside_the_other_does_not_connect() =>
        Assert.Null(Metaball.Between(new Point(0, 0), 18, new Point(2, 0), 10));

    [Theory]
    [InlineData(44)] // a gap of 8 between the outlines: they reach for each other
    [InlineData(30)] // overlapping: the crease is filled
    public void Near_circles_connect_symmetrically(double distance)
    {
        var m = Metaball.Between(new Point(0, 18), 18, new Point(distance, 18), 18);
        Assert.NotNull(m);
        // Mirror image about the line through the centres.
        Assert.Equal(m!.P1.X, m.P2.X, 6);
        Assert.Equal(m.P1.Y - 18, 18 - m.P2.Y, 6);
        // Attaches on circle 1's side and circle 2's side.
        Assert.True(m.P1.X < m.P3.X);
    }

    [Fact]
    public void Neck_thins_as_they_pull_apart()
    {
        var near = Metaball.Between(new Point(0, 0), 18, new Point(40, 0), 18)!;
        var far = Metaball.Between(new Point(0, 0), 18, new Point(60, 0), 18)!;
        Assert.True(Waist(far) < Waist(near));
    }

    /// <summary>Width of the neck at its middle: the gap between the top and bottom curves' midpoints.</summary>
    private static double Waist(Metaball m)
    {
        static Point Mid(Point a, Point b, Point c, Point d) =>
            new((a.X + 3 * b.X + 3 * c.X + d.X) / 8, (a.Y + 3 * b.Y + 3 * c.Y + d.Y) / 8);
        return Math.Abs(Mid(m.P1, m.H1, m.H3, m.P3).Y - Mid(m.P4, m.H4, m.H2, m.P2).Y);
    }
}
