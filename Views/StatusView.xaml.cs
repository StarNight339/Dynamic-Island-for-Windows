using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.Views;

/// <summary>
/// Volume and battery flashes. Volume is the user's own, so it stays neutral (the island's text colour); the battery
/// washes the island green while charging and red when low (any other accent brush counts as neutral).
/// </summary>
public partial class StatusView : IslandView
{
    private static readonly string[] WashingAccents = ["AccentGreen", "AccentRed"];

    private Color? _accent;

    public override bool CanExpand => false;
    public override Size CompactSize => new(320, CompactHeight);
    protected override FrameworkElement CompactPart => CompactRoot;
    protected override FrameworkElement ExpandedPart => ExpandedRoot;

    public StatusView() => InitializeComponent();

    public override Color? Accent => _accent;

    /// <param name="level">0..1, or null to hide the bar.</param>
    /// <param name="accent">
    /// Icon, bar and value colour for a state (AccentGreen / AccentRed), or null for neutral: then the island's own text
    /// colour <paramref name="neutralKey"/> is used, looked up from the window, so it follows the theme (dark text on
    /// Light) and the wash.
    /// </param>
    /// <param name="neutralKey">The text resource used when <paramref name="accent"/> is null.</param>
    public void Set(string glyph, string label, double? level, string value, Brush? accent, string neutralKey = "TextPrimary")
    {
        CompactRoot.Leading = glyph;
        CompactRoot.Label = label;
        LevelBar.Visibility = level is null ? Visibility.Collapsed : Visibility.Visible;
        LevelBar.Value = level ?? 0;
        ValueText.Text = value;
        if (accent is null)
        {
            CompactRoot.SetResourceReference(Parts.CompactRow.LeadingBrushProperty, neutralKey);
            LevelBar.SetResourceReference(ForegroundProperty, neutralKey);
            ValueText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, neutralKey);
        }
        else
        {
            CompactRoot.LeadingBrush = accent;
            LevelBar.Foreground = accent;
            ValueText.Foreground = accent;
        }

        var wash = accent is null ? null : WashFor(accent);
        if (wash != _accent)
        {
            _accent = wash;
            OnAccentChanged();
        }
        OnBubbleChanged();
    }

    /// <summary>The state colour <paramref name="accent"/> stands for, or null when it's a neutral (text) brush.</summary>
    private Color? WashFor(Brush accent)
    {
        if (accent is not SolidColorBrush { Color: var colour }) return null;
        foreach (var key in WashingAccents)
            if (ThemeColour(key) is { } c && c == colour) return c;
        return null;
    }

    public override BubbleInfo Bubble => new(CompactRoot.Leading as string ?? "", CompactRoot.LeadingBrush ?? Brushes.White);
}
