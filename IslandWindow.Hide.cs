using System.Windows.Media.Animation;
using DynamicIsland.Core;

namespace DynamicIsland;

public partial class IslandWindow
{
    // ---- Hide / show: shrink to a dot --------------------------------------------------------------------------

    /// <summary>Diameter of the dot the island shrinks into before it pops away.</summary>
    private const double DotSize = 10;

    /// <summary>Share of the hide spent letting go of the screen edge (the notch turns back into a capsule).</summary>
    private const double DetachEnd = 0.2;

    /// <summary>Share of the hide spent detaching and then shrinking into the dot; the rest is the dot popping away.</summary>
    private const double DotShrinkEnd = 0.8;

    /// <summary>
    /// Hiding (<see cref="_tuck"/> 0 → 1): an attached notch first lets go of the screen edge, then the capsule
    /// springs smaller and rounder toward its own centre until it's a dot. Showing grows it back out of the dot (with a
    /// bouncy spring it swells a little past its size and settles) and docks again last. Adjusts the capsule's shape
    /// in place and returns how far it has shrunk, how far the dot has popped and how far it has detached (0..1).
    /// </summary>
    private (double Shrink, double Pop, double Detach) DotHide(ref double width, ref double height, ref double radius)
    {
        var t = _tuck.Value;
        if (Math.Abs(t) < 0.0005)
        {
            TuckShift.Y = 0;
            return (0, 0, 0);
        }

        var detach = SmoothStep(Math.Clamp(t / DetachEnd, 0, 1));
        var shrink = t < 0
            ? Math.Max(t / DotShrinkEnd, -0.08) // the show's overshoot, a touch bigger
            : Math.Clamp((t - DetachEnd) / (DotShrinkEnd - DetachEnd), 0, 1);
        var fullHeight = height;
        width = Math.Max(0, width + (DotSize - width) * shrink);
        height = Math.Max(0, height + (DotSize - height) * shrink);
        radius = Math.Min(radius + (DotSize / 2 - radius) * Math.Max(shrink, 0), Math.Min(width, height) / 2);
        TuckShift.Y = (fullHeight - height) / 2; // shrink toward the centre, not the top
        return (shrink, SmoothStep(Math.Clamp((t - DotShrinkEnd) / (1 - DotShrinkEnd), 0, 1)), detach);
    }

    /// <summary>The dot pops away: it scales to nothing about its own centre. Fully gone, the island is click-through.</summary>
    private void LayoutDot(double top, double height, double pop)
    {
        TuckScale.CenterX = MainShift.X;
        TuckScale.CenterY = top + height / 2;
        TuckScale.ScaleX = TuckScale.ScaleY = 1 - pop;
        if (_hidden && _tuck.Target >= 1 && _tuck.IsSettled) Root.Opacity = 0;
    }

    /// <summary>Hides or shows the island when the user's choice, the fullscreen state or the current activity changes.</summary>
    private void UpdateVisibility(bool animate = true)
    {
        if (_hwnd == IntPtr.Zero) return;
        var hide = IslandVisibility.ShouldHide(UserHidden, _fullscreen, _activities.Current);
        if (hide == _hidden && animate) return;
        var changed = hide != _hidden;
        _hidden = hide;

        // Opacity 0 keeps the window alive but makes every pixel click-through.
        if (animate && Motion.ShrinkToHide)
        {
            // Shrinks into a dot that pops away (LayoutDot sets opacity 0 once it's gone), or grows back out of it.
            Root.BeginAnimation(OpacityProperty, null);
            Root.Opacity = 1;
            // Hiding: critically damped, aimed a little past the end so the pop finishes in finite time instead of
            // creeping. Showing: the island's own bounce (capped so it can't wobble), so it swells and settles.
            // Momentum carries over either way, so hide → show halfway reverses smoothly.
            var p = SpringParams.FromSettings(Motion);
            _tuck.Configure(hide
                ? p.WithStiffness(0.55).Critical()
                : p.WithStiffness(0.6).WithDampingRatio(Math.Max(p.DampingRatio, 0.55)));
            _tuck.Retarget(hide ? 1.06 : 0);
            _loop.Kick();
        }
        else
        {
            // Starting hidden: sit as the (popped) dot, so the first show grows out of it.
            _tuck.Snap(!animate && hide && Motion.ShrinkToHide ? 1.06 : 0);
            OnFrame();
            if (animate)
                Root.BeginAnimation(OpacityProperty, new DoubleAnimation(hide ? 0 : 1, TimeSpan.FromMilliseconds(200)));
            else
            {
                Root.BeginAnimation(OpacityProperty, null);
                Root.Opacity = hide ? 0 : 1;
            }
        }

        if (hide)
        {
            // Nobody can reach a hidden island; let go of hover so the quick panel / shelf close.
            _hoverDelay.Stop();
            _leaveDelay.Stop();
            if (_hover)
            {
                _hover = false;
                _bubbleHover = false;
                HoverEnded?.Invoke();
            }
        }
        else
        {
            NativeMethods.BringToTop(_hwnd); // break through over a fullscreen app right away
        }
        RetargetAttach();
        if (changed) HiddenChanged?.Invoke(hide);
    }
}
