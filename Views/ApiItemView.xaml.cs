using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Core;

namespace DynamicIsland.Views;

/// <summary>
/// The fixed template for everything sent to the local API (/notify and /progress) and for the app's own
/// notifications and progress (downloads, updates). Callers fill slots through <see cref="SetContent(ApiItemContent)"/>
/// and the progress methods; the view picks the layout (compact 300 × 36, open 400 × 76–140, or large 520 × 260–320
/// when a hero picture or figures are sent) and tells the island its <see cref="IslandView.Accent"/>.
/// </summary>
public partial class ApiItemView : IslandView
{
    /// <summary>Compact width when a progress ring is shown.</summary>
    public const double RingCompactWidth = 360;

    public const double OpenMinHeight = 76;
    public const double OpenMaxHeight = 140;
    public const double LargeMinHeight = 260;
    public const double LargeMaxHeight = 320;
    public const double HeroMaxWidth = 440;
    public const double HeroMaxHeight = 160;

    private const string CheckGlyph = "\uE73E";
    private const double BodyLineHeight = 17;
    private static readonly Color GreenColor = Color.FromRgb(0x34, 0xC7, 0x59);
    private static readonly Color DarkGlyph = Color.FromRgb(0x1C, 0x1C, 0x1E);

    private ApiItemContent _item = new();
    private bool _hasProgress;
    private bool _busy;
    private bool _done;
    private double _fraction;
    private string _status = "";
    private string _compactStatus = "";
    private Brush _accent = ApiItem.DefaultAccent;
    private Size _compactSize = new(CompactWidth, CompactHeight);
    private Size _expandedSize = new(OpenWidth, OpenMinHeight);
    private Color? _accentColor;
    private NotifyImage? _heroShown;

    public ApiItemView()
    {
        InitializeComponent();
        BuildCompact();
        Render();
    }

    /// <summary>Shorthand for plain items (title, body, icon or image, colour).</summary>
    /// <param name="icon">A Segoe Fluent Icons glyph (private-use char) or any text/emoji, shown in colour.</param>
    public ApiItemView(string title, string? body, string icon, Brush accent, NotifyImage? image = null) : this() =>
        SetContent(title, body, icon, accent, image);

    public override Size CompactSize => _compactSize;
    public override Size ExpandedSize => _expandedSize;
    protected override FrameworkElement CompactPart => CompactRoot;
    protected override FrameworkElement ExpandedPart => ExpandedRoot;

    /// <summary>The colour the island tints with: the sender's, Info blue by default, green once a progress is done.</summary>
    public override Color? Accent => _accentColor;

    /// <summary>A progress item can split off into the bubble (washed in the same colour as the island); a notification can't.</summary>
    public override BubbleInfo? Bubble =>
        _hasProgress ? new BubbleInfo(_item.Icon ?? "", _accent, _item.Image?.Still) : null;

    /// <summary>What is shown (as last set).</summary>
    public ApiItemContent Item => _item;

    /// <summary>True while the large (520 wide) layout is used.</summary>
    public bool IsLarge => _item.IsLarge;

    public void SetContent(ApiItemContent item)
    {
        _item = item;
        Render();
        OnBubbleChanged();
    }

    /// <param name="icon">A Segoe Fluent Icons glyph (private-use char) or any text/emoji, shown in colour.</param>
    /// <param name="image">When set, replaces <paramref name="icon"/> with a rounded image (animated GIFs loop).</param>
    public void SetContent(string title, string? body, string icon, Brush accent, NotifyImage? image) =>
        SetContent(new ApiItemContent { Title = title, Body = body, Icon = icon, Accent = accent, Image = image });

    /// <param name="fraction">0..1</param>
    public void SetProgress(double fraction)
    {
        var first = !_hasProgress;
        _hasProgress = true;
        _busy = false;
        _fraction = Math.Clamp(double.IsNaN(fraction) ? 0 : fraction, 0, 1);
        Render();
        if (first) OnBubbleChanged();
    }

    /// <summary>No known total (e.g. a browser download): a sliding bar, with <paramref name="status"/> in place of the percent.</summary>
    /// <param name="compactStatus">Shorter text for the compact notch; defaults to <paramref name="status"/>.</param>
    public void SetIndeterminate(string status, string? compactStatus = null)
    {
        var first = !_hasProgress;
        _hasProgress = true;
        _busy = true;
        _status = status;
        _compactStatus = compactStatus ?? status;
        Render();
        if (first) OnBubbleChanged();
    }

    /// <summary>Full green bar and a green check in the badge; the provider lets the activity expire shortly after.</summary>
    public void SetDone()
    {
        _done = true;
        SetProgress(1);
    }

    /// <summary>Back to the sender's colour and badge, e.g. when a finished id is reused for a new run.</summary>
    public void ClearDone()
    {
        if (!_done) return;
        _done = false;
        Render();
    }

    /// <summary>Starts the line along the bottom that empties over <paramref name="duration"/>, when the notification closes.</summary>
    public void StartCountdown(TimeSpan duration)
    {
        Countdown.Visibility = Visibility.Visible;
        CountdownScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0, duration));
    }

    // ---- rendering ----

    private void Render()
    {
        _accent = _done ? AppBrush("AccentGreen", GreenColor) : _item.Accent ?? ApiItem.DefaultAccent;
        var title = _item.Title ?? "";
        AutomationProperties.SetName(this, title);

        RenderBadges();
        RenderTitle(title);
        RenderCompactProgress();
        if (_item.IsLarge) RenderLarge();
        else RenderOpen();
        OpenLayout.Visibility = _item.IsLarge ? Visibility.Collapsed : Visibility.Visible;
        LargeLayout.Visibility = _item.IsLarge ? Visibility.Visible : Visibility.Collapsed;
        InAccent(Countdown, Border.BackgroundProperty);

        UpdateAccent();
        UpdateSizes();
    }

    private void RenderBadges()
    {
        var icon = _done ? CheckGlyph : _item.Icon ?? "";
        var image = _done ? null : _item.Image;
        var glyphBrush = ReadableOn(_accent);
        Badge(CompactBadge, CompactGlyph, CompactEmoji, 6);
        Badge(OpenBadge, OpenGlyph, OpenEmoji, 12);
        Badge(LargeBadge, LargeGlyph, LargeEmoji, 12);

        void Badge(Border badge, TextBlock glyph, Emoji.Wpf.TextBlock emoji, double imageRadius)
        {
            BadgeFill.Apply(badge, glyph, emoji, icon, _accent, image, imageRadius);
            glyph.Foreground = glyphBrush;
            emoji.Foreground = glyphBrush; // plain text; colour emoji keep their own colours
        }
    }

    /// <summary>The wordmark replaces the text (which stays the accessible name); without one, the text shows.</summary>
    private void RenderTitle(string title)
    {
        var wordmark = _item.TitleImage?.Still;
        Set(CompactTitle, CompactTitleImage);
        Set(OpenTitle, OpenTitleImage);
        Set(LargeTitle, LargeTitleImage);

        void Set(TextBlock text, Image image)
        {
            text.Text = title;
            text.Visibility = wordmark is null ? Visibility.Visible : Visibility.Collapsed;
            image.Source = wordmark;
            image.Visibility = wordmark is null ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetName(image, title);
        }

        foreach (var caption in new[] { OpenCaption, LargeCaption })
        {
            caption.Visibility = _item.Important == true ? Visibility.Visible : Visibility.Collapsed;
            InAccent(caption, TextBlock.ForegroundProperty);
        }
    }

    private bool ShowsRing => _hasProgress && !_busy && _item.ProgressStyle == ProgressStyle.Ring;

    private string PercentText => $"{Math.Floor(_fraction * 100):0}%";

    private void RenderCompactProgress()
    {
        CompactProgress.Visibility = Shown(_hasProgress);
        CompactRoot.Trailing = _hasProgress ? CompactProgress : null; // no empty gap after the title
        CompactRing.Visibility = Shown(ShowsRing);
        CompactBar.Visibility = Shown(_hasProgress && !_busy && !ShowsRing);
        CompactBusy.Visibility = Shown(_busy);
        CompactBar.Value = CompactRing.Value = _fraction;
        InAccent(CompactBar, ApiProgressShape.ForegroundProperty);
        InAccent(CompactRing, ApiProgressShape.ForegroundProperty);
        InAccent(CompactBusy, IndeterminateBar.ForegroundProperty);
        InAccent(CompactValue, TextBlock.ForegroundProperty);
        CompactValue.Text = _busy ? _compactStatus : PercentText;
    }

    private void RenderOpen()
    {
        var body = _item.Body ?? "";
        OpenBody.Text = body;
        OpenBody.Visibility = Shown(body.Length > 0);

        OpenValue.Visibility = Shown(_hasProgress && !_busy);
        OpenValue.Text = PercentText;
        InAccent(OpenValue, TextBlock.ForegroundProperty);

        OpenProgress.Visibility = Shown(_hasProgress);
        OpenBar.Visibility = Shown(!_busy);
        OpenBusy.Visibility = Shown(_busy);
        OpenBar.Value = _fraction;
        InAccent(OpenBar, ApiProgressShape.ForegroundProperty);
        InAccent(OpenBusy, IndeterminateBar.ForegroundProperty);
        OpenStatus.Text = _status;
        OpenStatus.Visibility = Shown(_busy && _status.Length > 0);
        CompactRowFill(OpenBarIcon, IconElement(_item.BarIcon, 18));
    }

    private void RenderLarge()
    {
        var stats = _item.Stats ?? [];
        Stat(0, Stat1, Stat1Icon, Stat1Value, Stat1Unit, Stat1Label, accent: false);
        Stat(1, Stat2, Stat2Icon, Stat2Value, Stat2Unit, Stat2Label, accent: true);

        void Stat(int i, Panel panel, ContentPresenter icon, TextBlock value, TextBlock unit, TextBlock label, bool accent)
        {
            var stat = i < stats.Count ? stats[i] : null;
            panel.Visibility = Shown(stat is not null);
            value.Text = stat?.Value ?? "";
            if (accent) InAccent(value, TextBlock.ForegroundProperty);
            else value.ClearValue(TextBlock.ForegroundProperty);
            unit.Text = stat?.Unit?.ToUpper(CultureInfo.CurrentCulture) ?? "";
            unit.Visibility = Shown(unit.Text.Length > 0);
            label.Text = stat?.Label ?? "";
            label.Visibility = Shown(label.Text.Length > 0);
            CompactRowFill(icon, IconElement(stat?.Icon, 20));
        }

        LargeProgress.Visibility = Shown(_hasProgress);
        LargeBar.Visibility = Shown(!_busy);
        LargeBusy.Visibility = Shown(_busy);
        LargeBar.Value = _fraction;
        InAccent(LargeBar, ApiProgressShape.ForegroundProperty);
        InAccent(LargeBusy, IndeterminateBar.ForegroundProperty);
        CompactRowFill(LargeBarIcon, IconElement(_item.BarIcon, 20));
        LargeFigures.Visibility = Shown(stats.Count > 0 || _hasProgress);

        var hero = _item.Hero;
        Hero.Visibility = Shown(hero is not null);
        AutomationProperties.SetName(Hero, _item.Title ?? "");
        // Render runs on every progress update: (re)start an animated hero only when the picture changed, or it
        // would jump back to its first frame each time.
        if (ReferenceEquals(hero, _heroShown)) return;
        _heroShown = hero;
        Hero.Source = hero?.Still;
        if (hero is { IsAnimated: true })
            Hero.BeginAnimation(Image.SourceProperty, FrameAnimation(hero));
        else
            Hero.BeginAnimation(Image.SourceProperty, null);
    }

    /// <summary>A glyph / emoji in the accent, or a small picture fitted inside <paramref name="size"/>.</summary>
    private FrameworkElement? IconElement(ApiIcon? icon, double size)
    {
        if (icon is null) return null;
        if (icon.Image is { } image)
            return new Image { Source = image.Still, Stretch = Stretch.Uniform, Width = size, Height = size };
        var text = icon.Glyph ?? "";
        if (text.Length == 0) return null;
        if (BadgeFill.IsFluentGlyph(text))
        {
            var glyph = new TextBlock
            {
                Text = text, FontSize = size, TextTrimming = TextTrimming.None,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
            return InAccent(glyph, TextBlock.ForegroundProperty);
        }
        return InAccent(new Emoji.Wpf.TextBlock
        {
            Text = text, FontSize = size * 0.8,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        }, TextBlock.ForegroundProperty);
    }

    /// <summary>
    /// Text, bars and glyphs drawn on the washed capsule take <c>AccentActive</c>: the island's copy of this view's
    /// <see cref="Accent"/>, nudged to stay readable on the wash and the theme (a dark sender colour on a dark
    /// island, a pale one on a light theme). Only the badge fill keeps the raw colour; its glyph is picked to read on
    /// it (<see cref="ReadableOn"/>). Like the other views, nothing is set until the island hosts the view.
    /// </summary>
    internal const string AccentKey = "AccentActive";

    private static T InAccent<T>(T element, DependencyProperty property) where T : FrameworkElement
    {
        element.SetResourceReference(property, AccentKey);
        return element;
    }

    private static void CompactRowFill(ContentPresenter slot, object? content) => Parts.CompactRow.Fill(slot, content);

    private static Visibility Shown(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateAccent()
    {
        var color = (_accent as SolidColorBrush)?.Color;
        if (color == _accentColor) return;
        _accentColor = color;
        OnAccentChanged();
        if (_hasProgress) OnBubbleChanged(); // the bubble is washed in the accent too (e.g. green once done)
    }

    private void UpdateSizes()
    {
        var compact = CompactSizeFor(_hasProgress && !_busy, _item.ProgressStyle ?? ProgressStyle.Bar);
        Size expanded;
        if (_item.IsLarge)
        {
            var (height, heroHeight) = LargeLayoutFor(_item.Stats?.Count ?? 0, _hasProgress, HeroPixelSize(_item.Hero));
            Hero.MaxHeight = Math.Max(0, heroHeight);
            expanded = new Size(LargeWidth, height);
        }
        else
        {
            var lines = BodyLines(_item.Body ?? "", BodyWidth());
            expanded = new Size(OpenWidth, OpenHeightFor(lines, _item.Important == true, _item.TitleImage is not null, _hasProgress));
        }
        if (compact == _compactSize && expanded == _expandedSize) return;
        _compactSize = compact;
        _expandedSize = expanded;
        OnLayoutChanged();
    }

    /// <summary>Width the body wraps at: the open width minus padding, badge and (for progress) the value.</summary>
    private double BodyWidth() => OpenWidth - 44 - 62 - (_hasProgress && !_busy ? 70 : 0);

    private int BodyLines(string body, double width)
    {
        if (body.Length == 0) return 0;
        var text = new FormattedText(body, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(OpenBody.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 13, Brushes.White, 1.0)
        {
            MaxTextWidth = width,
            LineHeight = BodyLineHeight,
        };
        return text.Height > BodyLineHeight * 1.5 ? 2 : 1;
    }

    private static Size? HeroPixelSize(NotifyImage? hero) =>
        hero?.Still is { Width: > 0, Height: > 0 } s ? new Size(s.Width, s.Height) : null;

    // ---- size rules (pure; unit-tested) ----

    /// <summary>300 × 36; 360 wide while a progress ring is shown.</summary>
    internal static Size CompactSizeFor(bool showsValue, ProgressStyle style) =>
        new(showsValue && style == ProgressStyle.Ring ? RingCompactWidth : CompactWidth, CompactHeight);

    /// <summary>
    /// 400 wide; height from content, 76 to 140: padding 14 · header (badge 48, or caption + title + body if taller) ·
    /// bar row (12 + 6) for progress · bottom 14 (18 under a bar). A notification without body is the short one, 76.
    /// </summary>
    internal static double OpenHeightFor(int bodyLines, bool important, bool titleImage, bool progress)
    {
        var text = (important ? 16 : 0) + (titleImage ? 22 : 20) + (bodyLines > 0 ? 2 + BodyLineHeight * Math.Min(bodyLines, 2) : 0);
        var height = 14 + Math.Max(48, text) + (progress ? 12 + 6 + 18 : 14);
        return Math.Clamp(height, OpenMinHeight, OpenMaxHeight);
    }

    /// <summary>
    /// 520 wide, 260 to 320 high: padding 18 · badge row 40 · figures row (stats 70, bar only 36) · hero · padding 18.
    /// The hero is fitted inside 440 × 160 (never cropped) and shrinks further if the rows above leave less room.
    /// </summary>
    /// <returns>The island height and the hero's height (0 without one).</returns>
    internal static (double Height, double HeroHeight) LargeLayoutFor(int stats, bool progress, Size? heroPixels)
    {
        var rows = 18 + 40 + (stats > 0 ? 14 + 70 : progress ? 14 + 36 : 0) + 18.0;
        double hero = 0;
        if (heroPixels is { } p)
        {
            var fitted = Math.Min(HeroMaxHeight, HeroMaxWidth * p.Height / p.Width);
            hero = Math.Max(0, Math.Min(fitted, LargeMaxHeight - rows - 14));
        }
        var height = rows + (heroPixels is null ? 0 : 14 + hero);
        return (Math.Clamp(height, LargeMinHeight, LargeMaxHeight), hero);
    }

    // ---- helpers ----

    /// <summary>
    /// White when it reaches 3:1 on <paramref name="fill"/> (the WCAG level for icons), so the usual blue and red
    /// badges get white glyphs as in the mockup; near-black on light fills such as green, orange or yellow.
    /// </summary>
    internal static Brush ReadableOn(Brush fill) =>
        fill is SolidColorBrush s && ThemeManager.Contrast(Colors.White, s.Color) < 3 ? ApiItem.Frozen(DarkGlyph) : Brushes.White;

    private static Brush AppBrush(string key, Color fallback) =>
        Application.Current?.TryFindResource(key) as Brush ?? ApiItem.Frozen(fallback);

    private static ObjectAnimationUsingKeyFrames FrameAnimation(NotifyImage image)
    {
        var anim = new ObjectAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        var at = TimeSpan.Zero;
        for (var i = 0; i < image.Frames!.Length; i++)
        {
            anim.KeyFrames.Add(new DiscreteObjectKeyFrame(image.Frames[i], KeyTime.FromTimeSpan(at)));
            at += image.Delays![i];
        }
        anim.Duration = at;
        anim.Freeze();
        return anim;
    }
}
