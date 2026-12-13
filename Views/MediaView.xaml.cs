using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using DynamicIsland.Core;

namespace DynamicIsland.Views;

public partial class MediaView : IslandView
{
    private readonly List<ScaleTransform> _bars = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private TimeSpan _position, _duration;
    private DateTime _positionAt;
    private bool _playing;

    public event Action? PlayPauseRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;

    // PadExpanded 16 + header 56 + 14 + controls 52 + 20. Browsers often report no timeline; drop that row (14 + 16)
    // instead of leaving a gap. Lyrics add two lines (14 + 27 + 4 + 17).
    public override Size ExpandedSize =>
        new(OpenWidth, 158 + (_duration > TimeSpan.Zero ? 30 : 0) + (_lyrics is null ? 0 : 62));

    // A little wider with lyrics, so the line being sung fits between artwork and equalizer.
    public override Size CompactSize => new(_lyrics is null ? CompactWidth : 360, CompactHeight);

    private ImageSource? _art;
    private Color? _artColour;

    private readonly DispatcherTimer _lyricTick = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private Core.Lyrics? _lyrics;
    private int _lyricIndex = -2;
    protected override FrameworkElement CompactPart => CompactRoot;
    protected override FrameworkElement ExpandedPart => ExpandedRoot;

    public MediaView()
    {
        InitializeComponent();
        BuildBars(CompactBars, 4, 16);
        _tick.Tick += (_, _) => RenderTimeline();
        _lyricTick.Tick += (_, _) => RenderLyrics();
        // Only move while on the island; behind another activity (or gone) the bars would animate unseen forever.
        Loaded += (_, _) => ApplyMotion();
        Unloaded += (_, _) => ApplyMotion();
    }

    private void ApplyMotion()
    {
        var on = _playing && IsLoaded;
        AnimateBars(on);
        if (on) _tick.Start(); else _tick.Stop();
        // Lyrics follow the song only while it plays on the island; the timer just picks the line, it draws nothing.
        if (on && _lyrics is not null) _lyricTick.Start(); else _lyricTick.Stop();
        RenderLyrics();
    }

    /// <summary>The song's synced lyrics, or null for none (the lyric lines disappear and the island shrinks back).</summary>
    public void SetLyrics(Core.Lyrics? lyrics)
    {
        if (ReferenceEquals(lyrics, _lyrics)) return;
        var hadLyrics = _lyrics is not null;
        _lyrics = lyrics;
        _lyricIndex = -2;
        CompactLyric.Visibility = LyricsPanel.Visibility = lyrics is null ? Visibility.Collapsed : Visibility.Visible;
        CompactTitle.Visibility = lyrics is null ? Visibility.Visible : Visibility.Collapsed;
        ApplyMotion();
        if (hadLyrics != (lyrics is not null)) OnLayoutChanged();
    }

    private void RenderLyrics()
    {
        if (_lyrics is null) return;
        var index = _lyrics.IndexAt(CurrentPosition() + TimeSpan.FromMilliseconds(150)); // a hair early reads in sync
        if (index == _lyricIndex) return;
        var forward = index > _lyricIndex;
        _lyricIndex = index;

        var lines = _lyrics.Lines;
        var now = index >= 0 ? lines[index].Text : "";
        var next = index + 1 < lines.Count ? lines[index + 1].Text : "";
        if (now.Length == 0) now = "♪"; // intro or instrumental break
        LyricNow.Text = CompactLyric.Text = now;
        LyricNext.Text = next;

        // The new line rises into place (or drops, after seeking back).
        if (!IsLoaded) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(260);
        var from = forward ? 10 : -10;
        foreach (var (text, shift) in new[] { (LyricNow, LyricNowShift), (CompactLyric, CompactLyricShift) })
        {
            text.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
            shift.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(from, 0, duration) { EasingFunction = ease });
        }
    }

    public void Update(string title, string artist, ImageSource? art, bool playing)
    {
        TitleText.Text = CompactTitle.Text = string.IsNullOrWhiteSpace(title) ? "Unknown" : title;
        ArtistText.Text = artist;
        CompactArt.ImageSource = art;
        ExpandedArt.ImageSource = art;
        if (!ReferenceEquals(art, _art)) TakeColourFrom(art);
        SetPlaying(playing);
        OnBubbleChanged();
    }

    /// <summary>The colour of the album art (<see cref="DominantColour"/>), or the media default without usable art.</summary>
    public override Color? Accent => _artColour ?? ThemeColour("AccentMediaDefault");

    /// <summary>Reads the art's colour off the UI thread; a newer cover arriving meanwhile wins.</summary>
    private async void TakeColourFrom(ImageSource? art)
    {
        _art = art;
        Color? colour = null;
        if (art is BitmapSource { IsFrozen: true } bitmap)
        {
            try
            {
                colour = await Task.Run(() => DominantColour.From(bitmap));
            }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
            {
                colour = null; // unreadable art: the default colour
            }
        }
        else if (art is BitmapSource unfrozen)
        {
            colour = DominantColour.From(unfrozen); // can't cross threads; it's small
        }
        if (!ReferenceEquals(art, _art) || colour == _artColour) return;
        _artColour = colour;
        OnAccentChanged();
        OnBubbleChanged();
    }

    public override BubbleInfo Bubble =>
        new("", new SolidColorBrush(Accent ?? Colors.White), CompactArt.ImageSource);

    public void SetPlaying(bool playing)
    {
        if (playing != _playing)
        {
            // Freeze the extrapolated position at the moment playback state flips.
            _position = CurrentPosition();
            _positionAt = DateTime.UtcNow;
        }
        _playing = playing;
        PlayPauseButton.Content = playing ? "\uE769" : "\uE768";
        ApplyMotion();
        RenderTimeline();
    }

    public void UpdateTimeline(TimeSpan position, TimeSpan duration, DateTime updatedAtUtc)
    {
        _position = position;
        _duration = duration;
        _positionAt = updatedAtUtc;
        RenderTimeline();
        RenderLyrics(); // after a seek, jump to the right line straight away
    }

    private TimeSpan CurrentPosition()
    {
        var p = _playing ? _position + (DateTime.UtcNow - _positionAt) : _position;
        return _duration > TimeSpan.Zero && p > _duration ? _duration : p;
    }

    private void RenderTimeline()
    {
        TimelineRow.Visibility = _duration > TimeSpan.Zero ? Visibility.Visible : Visibility.Collapsed;
        if (_duration <= TimeSpan.Zero) return;
        var p = CurrentPosition();
        Progress.Value = p.TotalSeconds / _duration.TotalSeconds;
        PositionText.Text = FormatTime(p);
        DurationText.Text = FormatTime(_duration);
    }

    /// <summary>The equalizer: thin rounded bars in the art's colour, 2 px apart.</summary>
    private void BuildBars(Panel host, int count, double height)
    {
        for (var i = 0; i < count; i++)
        {
            var scale = new ScaleTransform(1, 0.3);
            var bar = new Rectangle
            {
                Width = 3,
                Height = height,
                RadiusX = 1.5,
                RadiusY = 1.5,
                Margin = new Thickness(i == 0 ? 0 : 2, 0, 0, 0),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale,
            };
            bar.SetResourceReference(Shape.FillProperty, "AccentActive");
            host.Children.Add(bar);
            _bars.Add(scale);
        }
    }

    private void AnimateBars(bool on)
    {
        for (var i = 0; i < _bars.Count; i++)
        {
            if (!on)
            {
                _bars[i].BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _bars[i].ScaleY = 0.3;
                continue;
            }
            var anim = new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(320 + (i * 137) % 260))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                BeginTime = TimeSpan.FromMilliseconds(i * 90),
            };
            Timeline.SetDesiredFrameRate(anim, Motion.LoopFrameRate);
            _bars[i].BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e) => PlayPauseRequested?.Invoke();
    private void Next_Click(object sender, RoutedEventArgs e) => NextRequested?.Invoke();
    private void Prev_Click(object sender, RoutedEventArgs e) => PreviousRequested?.Invoke();
}
