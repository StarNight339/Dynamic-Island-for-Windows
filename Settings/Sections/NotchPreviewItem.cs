using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using DynamicIsland.Core;
using DynamicIsland.Core.Settings;

namespace DynamicIsland.Settings.Sections;

/// <summary>
/// The top of the Appearance page: a strip of "desktop" under a 6 px black screen edge with a compact notch hanging
/// from it, painted with the current theme and, with activity colours on, washed in a sample media accent. Redrawn on
/// every <see cref="SettingItem.Refresh"/>, so it follows the settings live.
/// </summary>
public sealed class NotchPreviewItem : SettingItem
{
    /// <summary>The sample activity's colour (media without album art).</summary>
    public static readonly Color SampleAccent = Color.FromRgb(0xB0, 0x8C, 0xFF);

    /// <summary>
    /// How much of <see cref="ThemeSettings.ColourStrength"/> reaches the compact notch: the capsule takes a quiet
    /// wash when compact (Main.dc.html), the same share the island uses.
    /// </summary>
    public const double CompactWash = ThemeManager.WashCompact;

    private static readonly Color Desktop = Color.FromRgb(0x2E, 0x32, 0x3A);

    // A 300 × 36 compact notch with 10 px ears flaring into the screen edge and 18 px bottom corners.
    private const double Ear = 10;
    private static readonly Geometry Shape = Geometry.Parse(
        "M0,0 L320,0 A10,10 0 0 0 310,10 L310,18 A18,18 0 0 1 292,36 L28,36 A18,18 0 0 1 10,18 L10,10 A10,10 0 0 0 0,0 Z");

    public required Func<ThemeSettings> Get { get; init; }

    public override bool Standalone => true;

    public override FrameworkElement CreateEditor()
    {
        var body = new Path { Data = Shape };
        var wash = new Path { Data = Shape, Fill = new SolidColorBrush(SampleAccent) };
        var title = new TextBlock { Text = "Live preview", VerticalAlignment = VerticalAlignment.Center };
        title.SetResourceReference(FrameworkElement.StyleProperty, "Text.BodyStrong");
        var bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var h in new[] { 8.0, 14, 10 })
        {
            bars.Children.Add(new Border
            {
                Width = 3,
                Height = h,
                Margin = new Thickness(1, 0, 1, 0),
                CornerRadius = new CornerRadius(1.5),
                Background = new SolidColorBrush(SampleAccent),
            });
        }
        var art = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromRgb(0x5B, 0x3F, 0xC4)),
            Margin = new Thickness(0, 0, 8, 0),
        };

        var content = new DockPanel { Margin = new Thickness(Ear + 8, 0, Ear + 14, 0), LastChildFill = true };
        DockPanel.SetDock(art, Dock.Left);
        DockPanel.SetDock(bars, Dock.Right);
        content.Children.Add(art);
        content.Children.Add(bars);
        content.Children.Add(title);

        var notch = new Grid { Width = 320, Height = 36, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        notch.Children.Add(body);
        notch.Children.Add(wash);
        notch.Children.Add(content);

        var screen = new Border
        {
            Height = 96,
            Margin = new Thickness(0, 0, 0, 20),
            CornerRadius = new CornerRadius(4, 4, 20, 20),
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(0, 6, 0, 0),
            Background = new SolidColorBrush(Desktop),
            Child = notch,
            ToolTip = "How the island looks with these settings",
        };

        void Render()
        {
            var look = Describe(Get());
            body.Fill = look.Fill;
            wash.Opacity = look.Wash;
            title.Foreground = look.DarkText ? new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E)) : Brushes.White;
        }
        Render();
        PropertyChanged += (_, _) => Render();
        return screen;
    }

    /// <summary>What the preview paints for <paramref name="t"/>: the notch fill, the wash's opacity and the text colour.</summary>
    public static (Brush Fill, double Wash, bool DarkText) Describe(ThemeSettings t)
    {
        var effect = ThemeEffects.Normalize(t.Effect);
        var background = ThemeManager.ParseColor(t.Background, Colors.Black);
        var opacity = Math.Clamp(t.Opacity, effect == ThemeEffects.Glass ? 30 : 40, 100) / 100.0;
        var alpha = (byte)Math.Round(opacity * 255);
        Color A(Color c) => Color.FromArgb(alpha, c.R, c.G, c.B);

        var gradientTo = ThemeManager.ParseColor(t.GradientTo, background);
        var mesh = t.MeshColors.Select(c => ThemeManager.ParseColor(c, background)).ToList();
        Brush fill = effect switch
        {
            ThemeEffects.Gradient => new LinearGradientBrush(A(background), A(gradientTo), t.GradientAngle),
            ThemeEffects.Mesh when mesh.Count > 0 => Mesh(background, mesh, A),
            _ => new SolidColorBrush(A(background)),
        };

        // What the text sits on, as one colour (as ThemeManager works it out for the island).
        var surface = effect switch
        {
            ThemeEffects.Gradient => ThemeManager.Mix(background, gradientTo, 0.5),
            ThemeEffects.Mesh => ThemeManager.MeshSurface(background, mesh),
            _ => ThemeManager.Mix(Desktop, background, opacity),
        };
        var wash = t.ActivityColours ? t.ColourStrength * CompactWash : 0;
        // The text colour follows the island's rule (decided on the open wash, used for both layouts), not the
        // lighter compact wash drawn here, so the preview shows the ink the island will really use.
        Color? washColour = t.ActivityColours && t.ColourStrength > 0 ? SampleAccent : null;
        return (fill, wash, ThemeManager.WashedPrefersDarkText(surface, washColour, t.ColourStrength));
    }

    /// <summary>The mesh blobs as a soft horizontal blend over the base colour.</summary>
    private static LinearGradientBrush Mesh(Color background, List<Color> blobs, Func<Color, Color> withAlpha)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        for (var i = 0; i < blobs.Count; i++)
            brush.GradientStops.Add(new GradientStop(withAlpha(ThemeManager.Mix(background, blobs[i], 0.5)),
                blobs.Count == 1 ? 0 : i / (double)(blobs.Count - 1)));
        return brush;
    }
}
