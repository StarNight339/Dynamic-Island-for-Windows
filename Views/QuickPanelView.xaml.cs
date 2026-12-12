using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland.Views;

/// <summary>
/// The right-click panel: a strip of round buttons (timer, hide, file shelf, settings, exit), each on a soft wash of
/// its feature's colour. The timer button folds out the timer presets underneath; feature switches live in Settings.
/// Neutral itself (no accent): the island doesn't wash.
/// </summary>
public partial class QuickPanelView : IslandView
{
    private const double ButtonSize = 44;
    private const double ButtonGap = 10;
    private const double SidePadding = 16;
    private const double StripHeight = 12 + ButtonSize + 16; // ExpandedRoot's margin top / bottom
    private const double ChipsHeight = 12 + ChipHeight;
    private const double ChipHeight = 30;
    private const double ChipGap = 6;

    /// <summary>How strongly each feature's colour washes its button (like the island's open wash at the default).</summary>
    private const byte WashAlpha = 0x3D;

    private bool _timersOpen;

    public event Action<int>? TimerRequested;
    public event Action? CancelTimerRequested;
    public event Action? SettingsRequested;
    public event Action? ShelfRequested;
    public event Action? ExitRequested;
    public event Action? HideRequested;

    public override Size CompactSize => new(124, IdleHeight);

    public override Size ExpandedSize
    {
        get
        {
            var buttons = ShelfSlot.Visibility == Visibility.Visible ? 5 : 4;
            var strip = buttons * ButtonSize + (buttons - 1) * ButtonGap + 2 * SidePadding;
            if (!_timersOpen) return new Size(strip, StripHeight);
            // The presets on one line if they fit the large island, else wrapped onto more.
            var chips = ChipsWidth();
            var room = LargeWidth - 2 * SidePadding;
            var rows = Math.Max(1, (int)Math.Ceiling(chips / room));
            var width = Math.Max(strip, Math.Min(chips, room) + 2 * SidePadding);
            return new Size(width, StripHeight + ChipsHeight + (rows - 1) * ChipHeight);
        }
    }

    protected override FrameworkElement CompactPart => CompactRoot;
    protected override FrameworkElement ExpandedPart => ExpandedRoot;

    public QuickPanelView()
    {
        InitializeComponent();
        // On the island the accents are the island's (nudged for contrast); refresh the washes from them.
        Loaded += (_, _) => ApplyWashes();
    }

    /// <summary>Refreshes the panel; call before showing so the island sizes itself to the content.</summary>
    /// <param name="shelfCount">Files on the shelf, or null to leave the shelf button out (shelf switched off).</param>
    public void Populate(IEnumerable<int> presets, bool timerRunning, int? shelfCount = null)
    {
        ShelfSlot.Visibility = shelfCount is null ? Visibility.Collapsed : Visibility.Visible;
        ShelfBadge.Visibility = shelfCount is > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShelfCount.Text = shelfCount is > 99 ? "99+" : shelfCount?.ToString() ?? "";

        TimerChips.Children.Clear();
        foreach (var minutes in presets.Take(5))
            TimerChips.Children.Add(Chip(FormatMinutes(minutes), () => TimerRequested?.Invoke(minutes)));
        if (timerRunning) TimerChips.Children.Add(Chip("Cancel", () => CancelTimerRequested?.Invoke()));
        TimerButton.ToolTip = timerRunning ? "Timer (running)" : "Timer";

        _timersOpen = false; // opens as the plain strip every time
        TimerChips.Visibility = Visibility.Collapsed;
        ApplyWashes();
    }

    /// <summary>A timer preset: orange text on a soft orange wash, like the timer button.</summary>
    private Button Chip(string text, Action click)
    {
        var chip = new Button
        {
            Style = (Style)FindResource("ChipButton"),
            Content = text,
            Height = ChipHeight,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(ChipGap / 2, 0, ChipGap / 2, 0),
        };
        chip.SetResourceReference(ForegroundProperty, "AccentTimer");
        chip.Background = Wash("AccentTimer");
        chip.Click += (_, _) => click();
        return chip;
    }

    private double ChipsWidth()
    {
        var total = 0.0;
        foreach (UIElement chip in TimerChips.Children)
        {
            chip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            total += chip.DesiredSize.Width;
        }
        return total;
    }

    private void ApplyWashes()
    {
        TimerButton.Background = Wash("AccentTimer");
        ShelfButton.Background = Wash("AccentShelf");
        ExitButton.Background = Wash("AccentRed");
        foreach (var chip in TimerChips.Children.OfType<Button>()) chip.Background = Wash("AccentTimer");
        if (TryFindResource("AccentShelf") is SolidColorBrush shelf)
            ShelfCount.Foreground = new SolidColorBrush(ThemeManager.InkOn(shelf.Color));
    }

    /// <summary>A soft wash of the colour behind <paramref name="key"/>.</summary>
    private Brush Wash(string key)
    {
        var c = (TryFindResource(key) as SolidColorBrush)?.Color ?? Colors.Gray;
        var brush = new SolidColorBrush(Color.FromArgb(WashAlpha, c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }

    private void Timer_Click(object sender, RoutedEventArgs e)
    {
        _timersOpen = !_timersOpen;
        TimerChips.Visibility = _timersOpen ? Visibility.Visible : Visibility.Collapsed;
        OnLayoutChanged(); // the island grows to fit the presets (or shrinks back)
    }

    private void Shelf_Click(object sender, RoutedEventArgs e) => ShelfRequested?.Invoke();
    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void Hide_Click(object sender, RoutedEventArgs e) => HideRequested?.Invoke();
    private void Exit_Click(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();
}
