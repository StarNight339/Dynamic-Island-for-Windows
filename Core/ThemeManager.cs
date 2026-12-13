using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Core.Settings;

namespace DynamicIsland.Core;

/// <summary>
/// Applies <see cref="ThemeSettings"/> to the island, live: the capsule's background (solid / gradient / mesh /
/// glass), text colours and accents that stay readable on it (by contrast ratio), font, size and corner radius.
/// Text and surface brushes go into the island window's resources only, so the settings window keeps its own look.
/// </summary>
public sealed class ThemeManager
{
    private static readonly Color DarkText = Color.FromRgb(0x1C, 0x1C, 0x1E);

    private readonly IslandWindow _window;
    private readonly SettingsStore _settings;
    private readonly List<AnimationClock> _clocks = [];

    public ThemeManager(IslandWindow window, SettingsStore settings)
    {
        _window = window;
        _settings = settings;
        settings.Changed += id =>
        {
            if (id == ThemeSettings.SectionId) Apply();
        };
        window.HiddenChanged += hidden =>
        {
            // Nobody sees the colours while the island is hidden; don't spend frames on them.
            foreach (var clock in _clocks)
            {
                if (hidden) clock.Controller?.Pause();
                else clock.Controller?.Resume();
            }
        };
        Apply();
    }

    public void Apply()
    {
        var t = _settings.Get<ThemeSettings>();
        StopAnimations();

        var effect = ThemeEffects.Normalize(t.Effect);
        var background = ParseColor(t.Background, Colors.Black);
        // Glass may go thinner than the rest, but never so thin that text gets lost on a busy desktop.
        var opacity = Math.Clamp(t.Opacity, effect == ThemeEffects.Glass ? 30 : 40, 100) / 100.0;
        var alpha = (byte)Math.Round(opacity * 255);
        var mesh = (t.MeshColors.Count > 0 ? t.MeshColors : new ThemeSettings().MeshColors)
            .Select(c => ParseColor(c, Colors.Transparent)).ToList();
        var gradientTo = ParseColor(t.GradientTo, background);

        // What the text actually sits on, as one colour: the basis for readable text and accents.
        var surface = effect switch
        {
            ThemeEffects.Gradient => Mix(background, gradientTo, 0.5),
            ThemeEffects.Mesh => MeshSurface(background, mesh),
            ThemeEffects.Glass => GlassSurface(background, opacity),
            _ => background,
        };
        var darkText = PrefersDarkText(surface);
        ApplyTextColors(darkText);
        ApplyAccents(t, surface);
        ApplyFont(t.Font);

        var pill = effect switch
        {
            ThemeEffects.Gradient => CreateGradient(WithAlpha(background, alpha), WithAlpha(gradientTo, alpha), t),
            ThemeEffects.Mesh => CreateMesh(WithAlpha(background, alpha), mesh, alpha, t),
            // The desktop shows through the tint (frosted by the grain overlay and lit by the rim).
            ThemeEffects.Glass => Freeze(new SolidColorBrush(WithAlpha(background, alpha))),
            _ => Freeze(new SolidColorBrush(WithAlpha(background, alpha))),
        };

        _window.ApplyLook(pill, effect, t.Texture, Math.Clamp(t.TextureStrength, 1, 10) / 10.0, darkText);
        _window.ApplyWash(t.ActivityColours, t.ColourStrength, surface);
        _window.ApplyShape(Math.Clamp(t.Scale, 80, 130) / 100.0, Math.Clamp(t.CornerRadius, 12, 48));
    }

    /// <summary>The desktop under glass is unknown; assume a mid-dark one.</summary>
    internal static readonly Color AssumedDesktop = Color.FromRgb(0x50, 0x50, 0x55);

    public static Color GlassSurface(Color tint, double opacity) => Mix(AssumedDesktop, tint, Math.Clamp(opacity, 0, 1));

    /// <summary>Mesh blobs fade to transparent, so the base colour shows through about half the surface.</summary>
    public static Color MeshSurface(Color background, IReadOnlyList<Color> blobs)
    {
        if (blobs.Count == 0) return background;
        var avg = Color.FromRgb((byte)blobs.Average(c => c.R), (byte)blobs.Average(c => c.G), (byte)blobs.Average(c => c.B));
        return Mix(background, avg, 0.5);
    }

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    /// <summary>WCAG contrast ratio between two colours, 1 (none) to 21 (black on white).</summary>
    public static double Contrast(Color a, Color b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>Dark text when it contrasts more with <paramref name="surface"/> than white does.</summary>
    public static bool PrefersDarkText(Color surface) => Contrast(DarkText, surface) > Contrast(Colors.White, surface);

    /// <summary>The text colour for <paramref name="surface"/> (e.g. a glyph on an accent-filled button).</summary>
    public static Color InkOn(Color surface) => PrefersDarkText(surface) ? DarkText : Colors.White;

    /// <summary>
    /// <paramref name="accent"/> made readable on <paramref name="surface"/>: if it's under <paramref name="minimum"/>:1
    /// contrast, it's mixed toward white (dark surface) or black (light surface) just until it is, keeping its hue.
    /// </summary>
    public static Color EnsureContrast(Color accent, Color surface, double minimum = 3)
    {
        if (Contrast(accent, surface) >= minimum) return accent;
        var toward = PrefersDarkText(surface) ? Colors.Black : Colors.White;
        for (var step = 1; step <= 20; step++)
        {
            var c = Mix(accent, toward, step / 20.0);
            if (Contrast(c, surface) >= minimum) return c;
        }
        return toward;
    }

    /// <summary>How much of an activity's colour washes over the capsule, per unit of colour strength: compact.</summary>
    public const double WashCompact = 0.4;

    /// <summary>The same for the open island (the strongest wash, so contrast is checked against it).</summary>
    public const double WashOpen = 0.6;

    /// <summary>The capsule's colour under a wash of <paramref name="accent"/> (strength × compact / open share).</summary>
    public static Color Washed(Color surface, Color accent, double wash) => Mix(surface, accent, Math.Clamp(wash, 0, 1));

    /// <summary>
    /// Whether the content takes dark text on the capsule washed in <paramref name="wash"/> (null = no wash) at
    /// <paramref name="strength"/>. Decided on the open island's wash, the strongest, and used for both layouts; the
    /// island and the settings preview both ask here, so they always agree.
    /// </summary>
    public static bool WashedPrefersDarkText(Color surface, Color? wash, double strength) =>
        PrefersDarkText(wash is { } c ? Washed(surface, c, strength * WashOpen) : surface);

    /// <summary>
    /// <paramref name="accent"/> as the island draws it: at least 3:1 against the capsule even where the capsule is
    /// washed in that same colour (the open island at <paramref name="strength"/>), or against the plain surface when
    /// activity colours are off.
    /// </summary>
    public static Color IslandAccent(Color accent, Color surface, bool activityColours, double strength) =>
        EnsureContrast(accent, activityColours ? Washed(surface, accent, strength * WashOpen) : surface);

    /// <summary>Text and surface brushes for a light (<paramref name="darkText"/>) or dark capsule, by resource key.</summary>
    public static IEnumerable<(string Key, Brush Brush)> TextBrushes(bool darkText)
    {
        var ink = darkText ? DarkText : Colors.White;
        yield return ("TextPrimary", SolidBrush(ink, 0xFF));
        yield return ("TextSecondary", SolidBrush(ink, darkText ? (byte)0xA6 : (byte)0x99));
        yield return ("Track", SolidBrush(ink, darkText ? (byte)0x26 : (byte)0x33));
        yield return ("SurfaceTile", SolidBrush(ink, darkText ? (byte)0x14 : (byte)0x1C));
        yield return ("SurfaceHover", SolidBrush(ink, darkText ? (byte)0x24 : (byte)0x2C));
        yield return ("SurfaceBase", SolidBrush(darkText ? Color.FromRgb(0xF2, 0xF2, 0xF7) : Color.FromRgb(0x1C, 0x1C, 0x1E), 0xFF));
    }

    // ---- pure helpers (unit-tested) ----

    /// <summary>"#RRGGBB", "RRGGBB", "#AARRGGBB" or a colour name; <paramref name="fallback"/> when it can't be read.</summary>
    public static Color ParseColor(string? text, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        var s = text.Trim();
        if (!s.StartsWith('#') && (s.Length is 6 or 8) && s.All(Uri.IsHexDigit)) s = "#" + s;
        try
        {
            return (Color)ColorConverter.ConvertFromString(s);
        }
        catch (FormatException)
        {
            return fallback;
        }
    }

    public static string ToHex(Color c) => c.A == 255
        ? $"#{c.R:X2}{c.G:X2}{c.B:X2}"
        : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>WCAG relative luminance, 0 (black) to 1 (white).</summary>
    public static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    // ---- resources ----

    private void ApplyTextColors(bool lightBackground)
    {
        foreach (var (key, brush) in TextBrushes(lightBackground)) _window.Resources[key] = brush;
    }

    /// <summary>Activity colours with no setting of their own: fixed in the tokens, nudged for contrast on the island.</summary>
    private static readonly string[] TokenAccents = ["AccentInfo", "AccentProgress", "AccentShelf", "AccentMediaDefault"];

    /// <summary>
    /// The accents as chosen go to the app (settings window); the island gets them nudged to at least 3:1 contrast
    /// against its own surface, so an orange timer or a green "done" never vanishes on a light or colourful theme.
    /// The check is made against the surface washed in the accent's own colour (<see cref="IslandAccent"/>), since
    /// that's what an activity's accents sit on. The timer follows the orange setting; the other activity colours
    /// come from the tokens (Themes/Tokens.xaml) and only get the island's nudge.
    /// </summary>
    private void ApplyAccents(ThemeSettings t, Color surface)
    {
        var defaults = new ThemeSettings();
        var accents = new (string Key, Color Color)[]
        {
            ("AccentClaude", t.UseWindowsAccent ? SystemParameters.WindowGlassColor : ParseColor(t.Accent, ParseColor(defaults.Accent, Colors.Orange))),
            ("AccentGreen", ParseColor(t.Green, ParseColor(defaults.Green, Colors.Green))),
            ("AccentOrange", ParseColor(t.Orange, ParseColor(defaults.Orange, Colors.Orange))),
            ("AccentRed", ParseColor(t.Red, ParseColor(defaults.Red, Colors.Red))),
            ("AccentTimer", ParseColor(t.Orange, ParseColor(defaults.Orange, Colors.Orange))),
        };
        var app = Application.Current.Resources;
        foreach (var (key, color) in accents)
        {
            app[key] = SolidBrush(color, 0xFF);
            _window.Resources[key] = SolidBrush(IslandAccent(color, surface, t.ActivityColours, t.ColourStrength), 0xFF);
        }
        foreach (var key in TokenAccents)
        {
            if (app[key + "Color"] is not Color color) continue;
            _window.Resources[key] = SolidBrush(IslandAccent(color, surface, t.ActivityColours, t.ColourStrength), 0xFF);
        }
    }

    private void ApplyFont(string font)
    {
        if (string.IsNullOrWhiteSpace(font))
        {
            _window.Resources.Remove("UiFont"); // back to the app default
            return;
        }
        // Keep the defaults as fallbacks so a missing font (or Thai text) still renders.
        _window.Resources["UiFont"] = new FontFamily($"{font.Trim()}, Segoe UI Variable Text, Segoe UI, Leelawadee UI");
    }

    // ---- brushes ----

    private Brush CreateGradient(Color from, Color to, ThemeSettings t)
    {
        var angle = t.GradientAngle * Math.PI / 180;
        var dx = Math.Cos(angle) / 2;
        var dy = Math.Sin(angle) / 2;
        var brush = new LinearGradientBrush(from, to, new Point(0.5 - dx, 0.5 - dy), new Point(0.5 + dx, 0.5 + dy));
        if (!t.AnimateColors) return Freeze(brush);

        // Spin the gradient slowly around the middle of the capsule.
        var rotate = new RotateTransform(0, 0.5, 0.5);
        brush.RelativeTransform = rotate;
        Animate(rotate, RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, Seconds(t.AnimationSeconds) * 2) { RepeatBehavior = RepeatBehavior.Forever });
        return brush;
    }

    /// <summary>
    /// A mesh gradient: the base colour with four soft radial blobs on top that blend where they overlap.
    /// When animated, each blob drifts on its own path at its own speed, so the pattern never repeats exactly.
    /// </summary>
    private Brush CreateMesh(Color background, IReadOnlyList<Color> blobs, byte alpha, ThemeSettings t)
    {
        Point[] homes = [new(0.15, 0.2), new(0.85, 0.25), new(0.3, 0.9), new(0.8, 0.85)];
        double[] periods = [1.0, 1.3, 1.7, 2.1];
        var unit = new RectangleGeometry(new Rect(0, 0, 1, 1));

        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(background), null, unit));
        for (var i = 0; i < homes.Length; i++)
        {
            var color = blobs[i % blobs.Count];
            var a = (byte)(color.A * alpha / 255);
            var blob = new RadialGradientBrush
            {
                Center = homes[i],
                GradientOrigin = homes[i],
                RadiusX = 0.75,
                RadiusY = 0.9,
                GradientStops =
                {
                    new GradientStop(WithAlpha(color, a), 0),
                    new GradientStop(WithAlpha(color, (byte)(a * 0.45)), 0.45),
                    new GradientStop(WithAlpha(color, 0), 1),
                },
            };
            group.Children.Add(new GeometryDrawing(blob, null, unit));

            if (!t.AnimateColors) continue;
            var path = DriftPath(homes[i], i, Seconds(t.AnimationSeconds) * periods[i]);
            Animate(blob, RadialGradientBrush.CenterProperty, path);
            Animate(blob, RadialGradientBrush.GradientOriginProperty, path.Clone());
        }

        var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
        return t.AnimateColors ? brush : Freeze(brush);
    }

    /// <summary>A slow loop around <paramref name="home"/> through a few waypoints, eased so it never jerks.</summary>
    private static PointAnimationUsingKeyFrames DriftPath(Point home, int seed, TimeSpan period)
    {
        var random = new Random(seed * 7919 + 17);
        var animation = new PointAnimationUsingKeyFrames { Duration = period, RepeatBehavior = RepeatBehavior.Forever };
        const int steps = 4;
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        for (var s = 1; s <= steps; s++)
        {
            var target = s == steps
                ? home
                : new Point(Math.Clamp(home.X + (random.NextDouble() - 0.5) * 0.7, -0.1, 1.1),
                            Math.Clamp(home.Y + (random.NextDouble() - 0.5) * 0.8, -0.1, 1.1));
            animation.KeyFrames.Add(new EasingPointKeyFrame(target, KeyTime.FromPercent(s / (double)steps), ease));
        }
        return animation;
    }

    private void Animate(Animatable target, DependencyProperty property, AnimationTimeline animation)
    {
        Timeline.SetDesiredFrameRate(animation, Views.Motion.LoopFrameRate); // slow colour drift; 30 fps is plenty
        var clock = animation.CreateClock();
        target.ApplyAnimationClock(property, clock);
        _clocks.Add(clock);
    }

    private void StopAnimations()
    {
        foreach (var clock in _clocks) clock.Controller?.Stop();
        _clocks.Clear();
    }

    private static TimeSpan Seconds(int seconds) => TimeSpan.FromSeconds(Math.Clamp(seconds, 3, 120));

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static SolidColorBrush SolidBrush(Color c, byte alpha) => Freeze(new SolidColorBrush(WithAlpha(c, alpha)));

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
