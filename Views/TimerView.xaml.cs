using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.Views;

public partial class TimerView : IslandView
{
    public event Action? CancelRequested;
    public event Action? AddMinuteRequested;

    // PadExpanded 16 + 80 (chip 28 + 8 + cancel 44; caption 15 + 4 + countdown 44 + 10 + bar 5 beside it) + 20.
    public override Size ExpandedSize => new(OpenWidth, 116);
    protected override FrameworkElement CompactPart => CompactRoot;
    protected override FrameworkElement ExpandedPart => ExpandedRoot;

    public TimerView() => InitializeComponent();

    public override Color? Accent => ThemeColour("AccentTimer");

    public override BubbleInfo Bubble => new("", (Brush)FindResource("AccentTimer"));

    /// <param name="total">The full length (including added minutes); the bar shows how much of it is left.</param>
    public void SetRemaining(TimeSpan remaining, TimeSpan total)
    {
        var rounded = TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, remaining.TotalSeconds)));
        Remaining.Text = CompactRemaining.Text = FormatTime(rounded);
        Bar.Value = CompactBar.Value = total > TimeSpan.Zero ? Math.Clamp(remaining / total, 0, 1) : 0;
        var minutes = (int)Math.Round(total.TotalMinutes);
        CaptionText.Text = minutes > 0 ? $"TIMER · {FormatMinutes(minutes).ToUpperInvariant()}" : "TIMER";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => CancelRequested?.Invoke();
    private void AddMinute_Click(object sender, RoutedEventArgs e) => AddMinuteRequested?.Invoke();
}
