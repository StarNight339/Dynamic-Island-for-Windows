using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DynamicIsland.Views;

/// <summary>The split-off bubble's content: an image (album art, app icon) or an icon in an accent colour.</summary>
/// <param name="Icon">A Segoe Fluent Icons glyph, or any short text / symbol.</param>
public sealed record BubbleInfo(string Icon, Brush Accent, ImageSource? Image = null);

/// <summary>
/// Base for everything shown inside the island. Each view has a compact layout (the pill) and an
/// expanded layout (hover / notification); the window sizes the island from <see cref="CompactSize"/>
/// and <see cref="ExpandedSize"/>.
/// </summary>
public abstract class IslandView : UserControl
{
    // Standard sizes of the redesign (Main.dc.html). Views still pick their own sizes; these are what they move to.
    public const double IdleHeight = 32;
    public const double CompactHeight = 36;
    public const double CompactWidth = 300;
    public const double OpenWidth = 400;
    public const double LargeWidth = 520;

    public virtual Size CompactSize => new(300, 36);
    public virtual Size ExpandedSize => new(400, 150);

    /// <summary>False when hovering should not open an expanded layout.</summary>
    public virtual bool CanExpand => true;

    protected abstract FrameworkElement CompactPart { get; }
    protected abstract FrameworkElement ExpandedPart { get; }

    public bool IsExpanded { get; private set; }

    public void SetExpanded(bool expanded)
    {
        IsExpanded = expanded && CanExpand;
        CompactPart.Visibility = IsExpanded ? Visibility.Collapsed : Visibility.Visible;
        ExpandedPart.Visibility = IsExpanded ? Visibility.Visible : Visibility.Collapsed;
    }

    public Size CurrentSize => IsExpanded ? ExpandedSize : CompactSize;

    /// <summary>The size the island lays this view out at: room for both layouts, so they can cross-fade.</summary>
    public Size LayoutSize => CanExpand
        ? new Size(Math.Max(CompactSize.Width, ExpandedSize.Width), Math.Max(CompactSize.Height, ExpandedSize.Height))
        : CompactSize;

    /// <summary>
    /// Content follows the container a beat later: as the island opens (<paramref name="progress"/> 0 → 1) the compact
    /// layout fades out early while growing slightly, and the expanded one fades in late while settling from a little
    /// smaller. Only uniform scale and opacity, so text is never squashed. Called every frame by the island; at rest
    /// (<paramref name="settled"/>) the hidden layout is collapsed so it neither draws nor takes clicks.
    /// </summary>
    public void Blend(double progress, bool settled)
    {
        Fit(CompactPart, CompactSize);
        Fit(ExpandedPart, ExpandedSize);
        if (!CanExpand)
        {
            Show(CompactPart, 1, 1);
            Show(ExpandedPart, 0, 1);
            return;
        }

        var e = Math.Clamp(progress, 0, 1);
        var compact = 1 - SmoothStep(Math.Clamp(e / 0.45, 0, 1));
        var expanded = SmoothStep(Math.Clamp((e - 0.3) / 0.7, 0, 1));
        if (settled)
        {
            compact = IsExpanded ? 0 : 1;
            expanded = IsExpanded ? 1 : 0;
        }
        Show(CompactPart, compact, 1 + 0.06 * (1 - compact));
        Show(ExpandedPart, expanded, 0.94 + 0.06 * expanded);
    }

    private static double SmoothStep(double x) => x * x * (3 - 2 * x);

    /// <summary>Each layout keeps its own size, pinned to the top centre, so both line up with the capsule.</summary>
    private static void Fit(FrameworkElement part, Size size)
    {
        part.HorizontalAlignment = HorizontalAlignment.Center;
        part.VerticalAlignment = VerticalAlignment.Top;
        part.Width = Math.Max(0, size.Width - part.Margin.Left - part.Margin.Right);
        part.Height = Math.Max(0, size.Height - part.Margin.Top - part.Margin.Bottom);
    }

    private static void Show(FrameworkElement part, double opacity, double scale)
    {
        part.Visibility = opacity > 0.001 ? Visibility.Visible : Visibility.Collapsed;
        part.Opacity = opacity;
        part.IsHitTestVisible = opacity > 0.5;
        if (part.RenderTransform is not ScaleTransform s)
        {
            part.RenderTransform = s = new ScaleTransform();
            part.RenderTransformOrigin = new Point(0.5, 0);
        }
        s.ScaleX = s.ScaleY = scale;
    }

    /// <summary>What the split-off bubble shows while this view is the runner-up activity; null = no bubble.</summary>
    public virtual BubbleInfo? Bubble => null;

    /// <summary>Raised when <see cref="Bubble"/> changes (new album art, a new Claude phase…).</summary>
    public event Action? BubbleChanged;

    protected void OnBubbleChanged() => BubbleChanged?.Invoke();

    /// <summary>
    /// This activity's colour (album art, timer orange…), which washes over the island; null = no wash (neutral).
    /// While the view is shown, the island also hands it back as resources for the view's own accents, made readable
    /// on that wash: <c>AccentActive</c> (≥ 3:1 on the washed capsule), <c>AccentActiveSoft</c> (a soft tile / round
    /// button behind an accent glyph) and <c>OnAccentActive</c> (text or a glyph on an <c>AccentActive</c> fill).
    /// Use them with DynamicResource; raise <see cref="AccentChanged"/> when the colour changes.
    /// </summary>
    public virtual Color? Accent => null;

    /// <summary>The colour of an accent brush as the theme defines it (Themes/Tokens.xaml or the user's choice); null if unknown.</summary>
    protected Color? ThemeColour(string key) =>
        (Application.Current?.TryFindResource(key) ?? TryFindResource(key)) is SolidColorBrush brush ? brush.Color : null;

    /// <summary>Raised when <see cref="Accent"/> changes (new album art, a new Claude phase…).</summary>
    public event Action? AccentChanged;

    protected void OnAccentChanged() => AccentChanged?.Invoke();

    /// <summary>Raised when <see cref="CompactSize"/> or <see cref="ExpandedSize"/> changed, so the island reshapes.</summary>
    public event Action? LayoutChanged;

    protected void OnLayoutChanged() => LayoutChanged?.Invoke();

    protected static string FormatTime(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    /// <summary>Label for a timer preset: "25 min", "1 h", "1 h 30".</summary>
    public static string FormatMinutes(int minutes) =>
        minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60}";
}
