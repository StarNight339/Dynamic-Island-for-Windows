using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DynamicIsland.Views;

public partial class ClaudeView : IslandView
{
    public enum Phase { Working, Waiting, Done }

    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private DateTime _startedAt = DateTime.UtcNow;

    public Phase Current { get; private set; }

    // PadExpanded 16 + title 20 + 2 + project 15 + 6 + detail (two lines) 34 + busy bar 10 + 5 + 20.
    public override Size ExpandedSize => new(OpenWidth, Current == Phase.Working ? 128 : 113);
    protected override FrameworkElement CompactPart => CompactRoot;
    protected override FrameworkElement ExpandedPart => ExpandedRoot;

    public ClaudeView()
    {
        InitializeComponent();
        _tick.Tick += (_, _) => RenderElapsed();
        // Sessions that ended, went stale or sit behind another activity aren't on the island; a running timer would
        // keep them alive forever and an endless spin would keep WPF rendering frames for nothing.
        Loaded += (_, _) => ApplyMotion();
        Unloaded += (_, _) => ApplyMotion();
    }

    private void ApplyMotion()
    {
        var on = Current == Phase.Working && IsLoaded;
        var spin = on
            ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(2.4)) { RepeatBehavior = RepeatBehavior.Forever }
            : null;
        if (spin is not null) Timeline.SetDesiredFrameRate(spin, Motion.LoopFrameRate);
        Spin.BeginAnimation(RotateTransform.AngleProperty, spin);
        CompactSpin.BeginAnimation(RotateTransform.AngleProperty, spin);
        if (on) _tick.Start(); else _tick.Stop();
    }

    /// <summary>Resets the elapsed clock; call when a new prompt is submitted.</summary>
    public void Restart() => _startedAt = DateTime.UtcNow;

    public void Set(Phase phase, string project, string detail)
    {
        var accentChanged = phase != Current;
        Current = phase;
        ProjectText.Text = project.ToUpperInvariant();
        DetailText.Text = detail;
        DetailText.Visibility = string.IsNullOrWhiteSpace(detail) ? Visibility.Collapsed : Visibility.Visible;

        var (title, label) = phase switch
        {
            Phase.Working => ("Claude is working", "Working"),
            Phase.Waiting => ("Claude needs you", "Needs you"),
            _ => ("Claude finished", "Done"),
        };
        TitleText.Text = title;
        CompactLabel.Text = label;
        var done = phase == Phase.Done;
        Spark.Visibility = CompactSpark.Visibility = done ? Visibility.Collapsed : Visibility.Visible;
        Check.Visibility = CompactCheck.Visibility = done ? Visibility.Visible : Visibility.Collapsed;

        WorkingBar.Visibility = phase == Phase.Working ? Visibility.Visible : Visibility.Collapsed;
        ApplyMotion();
        RenderElapsed();
        if (accentChanged) OnAccentChanged();
        OnBubbleChanged();
    }

    /// <summary>The phase's colour key: Claude while working, orange when it needs you, green when done.</summary>
    private string AccentKey => Current switch
    {
        Phase.Working => "AccentClaude",
        Phase.Waiting => "AccentOrange",
        _ => "AccentGreen",
    };

    public override Color? Accent => ThemeColour(AccentKey);

    public override BubbleInfo Bubble => new(Current == Phase.Done ? "" : "✳", (Brush)FindResource(AccentKey));

    private void RenderElapsed() =>
        Elapsed.Text = CompactElapsed.Text = FormatTime(DateTime.UtcNow - _startedAt);
}
