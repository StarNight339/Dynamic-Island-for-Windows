using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DynamicIsland.Views;

/// <summary>The idle island: a floating pill that opens into the time, the date and the battery. Neutral (no accent).</summary>
public partial class ClockView : IslandView
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };

    public override Size CompactSize => new(124, IdleHeight);

    // PadExpanded 16 + time 44 + 2 + date 17 + 20.
    public override Size ExpandedSize => new(OpenWidth, 99);

    protected override FrameworkElement CompactPart => CompactRoot;
    protected override FrameworkElement ExpandedPart => ExpandedRoot;

    public ClockView()
    {
        InitializeComponent();
        _tick.Tick += (_, _) => Render();
        _tick.Start();
        Render();
        SetBattery(null, false);
    }

    /// <param name="percent">null hides the battery (desktop PCs).</param>
    public void SetBattery(int? percent, bool charging)
    {
        BatteryPanel.Visibility = percent is null ? Visibility.Collapsed : Visibility.Visible;
        if (percent is not { } p) return;
        BatteryText.Text = $"{p}%";
        BatteryIcon.Text = BatteryGlyph(p, charging);
        // Green while it's fine or charging, red when low.
        var key = !charging && p <= 20 ? "AccentRed" : "AccentGreen";
        BatteryText.SetResourceReference(TextBlock.ForegroundProperty, key);
        BatteryIcon.SetResourceReference(TextBlock.ForegroundProperty, key);
    }

    /// <summary>Segoe Fluent battery glyphs: E850..E859 (0-90%), E83F full; EA93.. charging variants.</summary>
    public static string BatteryGlyph(int percent, bool charging)
    {
        var step = Math.Clamp(percent / 10, 0, 10);
        if (charging) return ((char)(0xE85A + Math.Min(step, 9))).ToString();
        return step >= 10 ? "" : ((char)(0xE850 + step)).ToString();
    }

    private void Render()
    {
        var now = DateTime.Now;
        TimeText.Text = now.ToString("HH:mm", CultureInfo.CurrentCulture);
        DateText.Text = now.ToString("dddd, d MMMM", CultureInfo.CurrentCulture);
    }
}
