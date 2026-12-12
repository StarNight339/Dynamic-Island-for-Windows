using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland.Views;

/// <summary>
/// The right-click panel: a slim strip of round icon buttons (timer, hide, file shelf, settings, exit). The timer
/// button folds out the timer presets underneath; feature switches live in Settings.
/// </summary>
public partial class QuickPanelView : IslandView
{
    private const double ButtonSize = 40;
    private const double ButtonGap = 8;
    private const double SidePadding = 12;

    private bool _timersOpen;

    public event Action<int>? TimerRequested;
    public event Action? CancelTimerRequested;
    public event Action? SettingsRequested;
    public event Action? ShelfRequested;
    public event Action? ExitRequested;
    public event Action? HideRequested;

    public override Size CompactSize => new(124, 32);

    public override Size ExpandedSize
    {
        get
        {
            var buttons = ShelfSlot.Visibility == Visibility.Visible ? 5 : 4;
            var strip = buttons * ButtonSize + (buttons - 1) * ButtonGap + 2 * SidePadding;
            return _timersOpen ? new Size(Math.Max(strip, 320), 60 + 34) : new Size(strip, 60);
        }
    }

    protected override FrameworkElement CompactPart => CompactRoot;
    protected override FrameworkElement ExpandedPart => ExpandedRoot;

    public QuickPanelView() => InitializeComponent();

    /// <summary>Refreshes the panel; call before showing so the island sizes itself to the content.</summary>
    /// <param name="shelfCount">Files on the shelf, or null to leave the shelf button out (shelf switched off).</param>
    public void Populate(IEnumerable<int> presets, bool timerRunning, int? shelfCount = null)
    {
        ShelfSlot.Visibility = shelfCount is null ? Visibility.Collapsed : Visibility.Visible;
        ShelfBadge.Visibility = shelfCount is > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShelfCount.Text = shelfCount is > 99 ? "99+" : shelfCount?.ToString() ?? "";

        TimerChips.Children.Clear();
        foreach (var minutes in presets.Take(5))
        {
            var chip = new Button { Style = (Style)FindResource("ChipButton"), Content = FormatMinutes(minutes) };
            chip.Click += (_, _) => TimerRequested?.Invoke(minutes);
            TimerChips.Children.Add(chip);
        }
        if (timerRunning)
        {
            var cancel = new Button { Style = (Style)FindResource("ChipButton"), Content = "Cancel" };
            cancel.SetResourceReference(ForegroundProperty, "AccentOrange");
            cancel.Click += (_, _) => CancelTimerRequested?.Invoke();
            TimerChips.Children.Add(cancel);
        }
        TimerButton.ToolTip = timerRunning ? "Timer (running)" : "Timer";

        _timersOpen = false; // opens as the plain strip every time
        TimerChips.Visibility = Visibility.Collapsed;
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
