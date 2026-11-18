using System.Windows.Media;
using DynamicIsland.Core.Settings;

namespace DynamicIsland.Core;

/// <summary>
/// A spring described by physics, not by a duration: how heavy the moving thing is (mass, i.e. momentum), how hard
/// the spring pulls it to its target (stiffness) and how much friction slows it (damping). How long a move takes and
/// whether it overshoots both fall out of these three.
/// </summary>
public readonly record struct SpringParams(double Mass, double Stiffness, double Damping)
{
    /// <summary>The island's original feel: damping ratio ≈ 0.72.</summary>
    public static SpringParams Default => new(1, 320, 26);

    /// <summary>1 = critically damped (fastest without overshoot), below 1 overshoots, above 1 is sluggish.</summary>
    public double DampingRatio => Damping / (2 * Math.Sqrt(Stiffness * Mass));

    /// <summary>Stiffer by <paramref name="factor"/> with the same damping ratio (same bounce, faster or slower).</summary>
    public SpringParams WithStiffness(double factor) =>
        this with { Stiffness = Stiffness * factor, Damping = Damping * Math.Sqrt(factor) };

    public SpringParams WithDampingRatio(double ratio) => this with { Damping = 2 * ratio * Math.Sqrt(Stiffness * Mass) };

    /// <summary>Same mass and stiffness, damped just enough not to overshoot (opacity, blur, hiding).</summary>
    public SpringParams Critical() => WithDampingRatio(1);

    /// <summary>Natural frequency ω = √(k / m), in radians per second: how fast it would swing without friction.</summary>
    public double Omega => Math.Sqrt(Stiffness / Mass);

    /// <summary>
    /// The settings as physics. Damping is kept at least 0.3 × critical, so a heavy, loose combination still settles
    /// in a couple of seconds instead of wobbling for ten.
    /// </summary>
    public static SpringParams FromSettings(MotionSettings m)
    {
        var p = new SpringParams(Math.Clamp(m.Mass, 50, 300) / 100.0, Math.Clamp(m.Stiffness, 100, 600), Math.Clamp(m.Damping, 5, 60));
        return p.DampingRatio < MinDampingRatio ? p.WithDampingRatio(MinDampingRatio) : p;
    }

    public const double MinDampingRatio = 0.3;
}

/// <summary>Damped mass on a spring (F = −k·x − c·v, a = F / m), integrated with small fixed sub-steps.</summary>
public sealed class Spring
{
    private SpringParams _p;

    public Spring(double value, SpringParams? physics = null, double tolerance = 0.05)
    {
        Value = Target = value;
        Tolerance = tolerance;
        _p = physics ?? SpringParams.Default;
    }

    public double Value { get; private set; }
    public double Target { get; set; }
    public double Velocity { get; private set; }
    public SpringParams Physics => _p;

    /// <summary>How close (in the spring's own units, and per second for velocity) counts as settled.</summary>
    public double Tolerance { get; }

    public bool IsSettled => Math.Abs(Value - Target) < Tolerance && Math.Abs(Velocity) < Tolerance;

    public void Configure(SpringParams physics) => _p = physics;

    /// <summary>
    /// Moves the target, keeping the current momentum: a reversal mid-move carries on for a moment and is then pulled
    /// back, it never restarts. From rest, <paramref name="launch"/> kicks it off toward the new target at
    /// launch × distance × ω (ω = √(k/m), so heavier things take off slower): a snappy start that the damping then
    /// settles softly. With launch 1 a critically damped spring moves as a pure exponential ease-out.
    /// </summary>
    public void Retarget(double target, double launch = 0)
    {
        if (launch > 0 && IsSettled && Math.Abs(target - Value) >= Tolerance)
            Velocity += (target - Value) * launch * _p.Omega;
        Target = target;
    }

    /// <summary>Jumps to <paramref name="value"/> at rest, without animating.</summary>
    public void Snap(double value)
    {
        Value = Target = value;
        Velocity = 0;
    }

    /// <summary>Starts from <paramref name="value"/> (keeping the target), e.g. to pop content in from a smaller scale.</summary>
    public void Reset(double value)
    {
        Value = value;
        Velocity = 0;
    }

    public void Step(double dt)
    {
        const double sub = 1.0 / 480;
        for (var t = 0.0; t < dt; t += sub)
        {
            var h = Math.Min(sub, dt - t);
            var force = -_p.Stiffness * (Value - Target) - _p.Damping * Velocity;
            Velocity += force / _p.Mass * h;
            Value += Velocity * h;
        }
        if (IsSettled)
        {
            Value = Target;
            Velocity = 0;
        }
    }
}

/// <summary>
/// Steps a set of springs off the WPF render loop and calls back once per frame.
/// Hooks <see cref="CompositionTarget.Rendering"/> only while something is moving, so a settled island costs nothing.
/// </summary>
public sealed class SpringLoop(Action onFrame, params Spring[] springs)
{
    private TimeSpan _last;
    private bool _running;

    public bool IsRunning => _running;

    /// <summary>Call after changing a target: runs until every spring has settled.</summary>
    public void Kick()
    {
        if (_running) return;
        _running = true;
        _last = TimeSpan.Zero;
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last) return;
        // First frame or a long stall: use one nominal frame instead of a huge jump.
        var dt = _last == TimeSpan.Zero ? 1.0 / 120 : Math.Min((now - _last).TotalSeconds, 1.0 / 20);
        _last = now;

        var settled = true;
        foreach (var spring in springs)
        {
            spring.Step(dt);
            settled &= spring.IsSettled;
        }
        onFrame();

        if (settled)
        {
            CompositionTarget.Rendering -= OnRendering;
            _running = false;
        }
    }
}
