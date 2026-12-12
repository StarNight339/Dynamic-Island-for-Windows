using System.Windows;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland;

public partial class IslandWindow
{
    // ---- Notch shape -------------------------------------------------------------------------------------------

    /// <summary>Ear radius of the attached notch: compact and open (blended with the open / close spring).</summary>
    internal const double EarCompact = 10, EarOpen = 18;

    /// <summary>The runner-up bubble hangs this far below the screen edge once the island is attached.</summary>
    private const double BubbleDrop = 4;

    // ---- Accent wash -------------------------------------------------------------------------------------------

    private bool _washEnabled = true;
    private double _washStrength = Core.Settings.ThemeSettings.DefaultColourStrength;
    private Color _surface = Colors.Black;
    private Color _washFrom, _washTo;
    private readonly SolidColorBrush _washBrush = new(Colors.Transparent);
    private readonly SolidColorBrush _bubbleWashBrush = new(Colors.Transparent);

    /// <summary>
    /// Theme: activity colours on / off, their strength (0..1) and the capsule's surface colour, so the wash and the
    /// text on it stay readable. Called by <see cref="ThemeManager"/>.
    /// </summary>
    public void ApplyWash(bool enabled, double strength, Color surface)
    {
        _washEnabled = enabled;
        _washStrength = Math.Clamp(double.IsFinite(strength) ? strength : 0, 0, 1);
        _surface = surface;
        UpdateWash();
        FillBubble();
    }

    /// <summary>
    /// Retargets the wash for the shown view's accent: a new colour crossfades from the one showing; no accent (or
    /// activity colours off) fades the wash out. Text that would get hard to read on the washed capsule flips to the
    /// other ink, for this view only.
    /// </summary>
    private void UpdateWash()
    {
        var accent = _washEnabled && _washStrength > 0 ? _shown?.Accent : null;
        if (accent is { } c)
        {
            c.A = 255;
            if (c != _washTo)
            {
                if (_washOn.Value < 0.01)
                {
                    _washFrom = _washTo = c; // nothing showing: just fade in, no crossfade from a stale colour
                    _washMix.Snap(1);
                }
                else
                {
                    _washFrom = WashColour();
                    _washTo = c;
                    _washMix.Reset(0);
                    _washMix.Target = 1;
                }
            }
            _washOn.Target = 1;
        }
        else
        {
            _washOn.Target = 0; // keeps its colour while it fades
        }
        UpdateWashInk(accent);
        _loop.Kick();
    }

    private Color WashColour() => ThemeManager.Mix(_washFrom, _washTo, Math.Clamp(_washMix.Value, 0, 1));

    /// <summary>The wash's colour and opacity this frame: strength × 0.4 compact, × 0.6 open.</summary>
    private void ApplyWashFrame()
    {
        var open = Math.Clamp(_blend.Value, 0, 1);
        var share = ThemeManager.WashCompact + (ThemeManager.WashOpen - ThemeManager.WashCompact) * open;
        var amount = Math.Clamp(_washOn.Value, 0, 1) * _washStrength * share;
        PillTint.Visibility = amount > 0.002 ? Visibility.Visible : Visibility.Collapsed;
        PillTint.Opacity = amount;
        _washBrush.Color = WashColour();
    }

    /// <summary>
    /// Text colours come from the theme's surface; a strong wash can flip which ink reads best. Then the content gets
    /// the other set of text brushes (in HostInner's resources, so only this activity's content changes). The shown
    /// view's own accent goes there too, nudged for contrast on its wash (see <see cref="IslandView.Accent"/>):
    /// AccentActive, AccentActiveSoft and OnAccentActive.
    /// </summary>
    private void UpdateWashInk(Color? wash)
    {
        var dark = ThemeManager.PrefersDarkText(_surface);
        var washedDark = wash is { } c
            ? ThemeManager.PrefersDarkText(ThemeManager.Washed(_surface, c, _washStrength * ThemeManager.WashOpen))
            : dark;
        var resources = HostInner.Resources;
        foreach (var (key, brush) in ThemeManager.TextBrushes(washedDark))
        {
            if (washedDark == dark) resources.Remove(key);
            else resources[key] = brush;
        }

        if (_shown?.Accent is { } accent)
        {
            accent.A = 255;
            var drawn = ThemeManager.IslandAccent(accent, _surface, _washEnabled, _washStrength);
            resources["AccentActive"] = Frozen(new SolidColorBrush(drawn));
            resources["AccentActiveSoft"] = Frozen(new SolidColorBrush(Color.FromArgb(0x38, drawn.R, drawn.G, drawn.B)));
            resources["OnAccentActive"] = Frozen(new SolidColorBrush(ThemeManager.InkOn(drawn)));
        }
        else
        {
            resources.Remove("AccentActive");
            resources.Remove("AccentActiveSoft");
            resources.Remove("OnAccentActive");
        }
    }

    private static SolidColorBrush Frozen(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }

    /// <summary>The bubble takes a wash of the runner-up's own colour, so the two activities are told apart at a glance.</summary>
    private void WashBubble(Color? accent)
    {
        if (accent is { } c && _washEnabled)
        {
            c.A = 255;
            _bubbleWashBrush.Color = c;
            BubbleTint.Opacity = _washStrength * ThemeManager.WashCompact;
            BubbleTint.Visibility = Visibility.Visible;
        }
        else
        {
            BubbleTint.Visibility = Visibility.Collapsed;
        }
    }
}

/// <summary>
/// One layer of the island's shape (base fill, accent wash, grain, glass): fills the notch outline and optionally
/// strokes the glass rim along it. Unlike a Path, it never gets clipped to its layout box, so the ears can flare past
/// the island's width. Hit-tested like any drawing: what's filled catches the mouse, the rest is click-through.
/// </summary>
public sealed class NotchLayer : FrameworkElement
{
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(NotchLayer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public static readonly DependencyProperty RimProperty = DependencyProperty.Register(
        nameof(Rim), typeof(Brush), typeof(NotchLayer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>When set, a 1 px rim is drawn just inside the outline (not along the screen edge).</summary>
    public Brush? Rim
    {
        get => (Brush?)GetValue(RimProperty);
        set => SetValue(RimProperty, value);
    }

    private Geometry? _shape, _rim, _top;
    private double _topOpacity;

    /// <param name="rim">The outline minus its top edge, or null for no rim.</param>
    /// <param name="top">The top edge, stroked with the rim at <paramref name="topOpacity"/> (fades out as it attaches).</param>
    public void SetShape(Geometry shape, Geometry? rim = null, Geometry? top = null, double topOpacity = 0)
    {
        _shape = shape;
        _rim = rim;
        _top = top;
        _topOpacity = topOpacity;
        InvalidateVisual();
    }

    protected override Geometry? GetLayoutClip(Size layoutSlotSize) => null;

    protected override void OnRender(DrawingContext dc)
    {
        if (_shape is null) return;
        dc.DrawGeometry(Fill, null, _shape);
        if (Rim is not { } rim || _rim is null) return;

        // Twice as thick, clipped to the shape: a crisp 1 px line on the inside, like a border.
        var pen = new Pen(rim, 2);
        dc.PushClip(_shape);
        dc.DrawGeometry(null, pen, _rim);
        if (_top is not null && _topOpacity > 0.01)
        {
            dc.PushOpacity(_topOpacity);
            dc.DrawGeometry(null, pen, _top);
            dc.Pop();
        }
        dc.Pop();
    }
}
