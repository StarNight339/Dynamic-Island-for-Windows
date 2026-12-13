using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Core;
using DynamicIsland.Providers;
using DynamicIsland.Views;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class ApiItemViewTests
{
    private static readonly Color Info = Color.FromRgb(0x0A, 0x84, 0xFF);
    private static readonly Color Green = Color.FromRgb(0x34, 0xC7, 0x59);

    private static T Find<T>(FrameworkElement root, string name) where T : class => (T)root.FindName(name);

    private static NotifyImage Picture(int width, int height)
    {
        var bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, new byte[width * height * 4], width * 4);
        bmp.Freeze();
        return new NotifyImage(bmp);
    }

    private static Brush Solid(Color c) => new SolidColorBrush(c);

    /// <summary>What the island hands its shown view as AccentActive (the accent nudged for contrast on its wash).</summary>
    private static readonly Color Island = Color.FromRgb(0x12, 0x34, 0x56);

    /// <summary>Puts the view in a host that provides AccentActive, as the island's HostInner does, and lays it out.</summary>
    private static Grid Hosted(ApiItemView view, Color accentActive)
    {
        var host = new Grid();
        host.Resources[ApiItemView.AccentKey] = Solid(accentActive);
        host.Children.Add(view);
        view.SetExpanded(true);
        host.Measure(new Size(600, 400));
        host.Arrange(new Rect(0, 0, 600, 400));
        host.UpdateLayout();
        return host;
    }

    // ---- size rules ----

    [Fact]
    public void Compact_is_300_by_36_and_360_only_for_a_ring()
    {
        Assert.Equal(new Size(300, 36), ApiItemView.CompactSizeFor(false, ProgressStyle.Ring));
        Assert.Equal(new Size(300, 36), ApiItemView.CompactSizeFor(true, ProgressStyle.Bar));
        Assert.Equal(new Size(360, 36), ApiItemView.CompactSizeFor(true, ProgressStyle.Ring));
    }

    [Theory]
    [InlineData(0, false, false, false, 76)] // short notification
    [InlineData(1, false, false, false, 76)] // one body line still fits beside the 48 badge
    [InlineData(2, false, false, false, 84)]
    [InlineData(2, true, false, false, 100)] // "Important" caption on top
    [InlineData(0, false, false, true, 98)] // progress: bar row under the header
    [InlineData(2, true, true, true, 124)]
    public void Open_height_follows_content(int bodyLines, bool important, bool titleImage, bool progress, double expected) =>
        Assert.Equal(expected, ApiItemView.OpenHeightFor(bodyLines, important, titleImage, progress));

    [Fact]
    public void Open_height_stays_between_76_and_140()
    {
        for (var lines = 0; lines <= 5; lines++)
        foreach (var flag in new[] { false, true })
        {
            var h = ApiItemView.OpenHeightFor(lines, flag, flag, flag);
            Assert.InRange(h, ApiItemView.OpenMinHeight, ApiItemView.OpenMaxHeight);
        }
    }

    [Theory]
    [InlineData(2, true, 1000, 300)] // wide picture: 440 wide → 132 high
    [InlineData(0, false, 300, 1000)] // tall picture: capped at 160
    [InlineData(2, true, 100, 100)] // square: what's left under the figures
    [InlineData(1, false, 0, 0)] // no hero
    [InlineData(0, true, 0, 0)]
    public void Large_layout_is_260_to_320_and_the_hero_fits_440_by_160(int stats, bool progress, double w, double h)
    {
        Size? hero = w > 0 ? new Size(w, h) : null;
        var (height, heroHeight) = ApiItemView.LargeLayoutFor(stats, progress, hero);
        Assert.InRange(height, ApiItemView.LargeMinHeight, ApiItemView.LargeMaxHeight);
        Assert.InRange(heroHeight, 0, ApiItemView.HeroMaxHeight);
        if (hero is { } p)
        {
            Assert.True(heroHeight * p.Width / p.Height <= ApiItemView.HeroMaxWidth + 0.001); // fitted, never cropped
            Assert.True(heroHeight > 0);
        }
        else Assert.Equal(0, heroHeight);
    }

    [Fact]
    public void Wide_hero_is_440_wide() =>
        Assert.Equal(132, ApiItemView.LargeLayoutFor(0, false, new Size(1000, 300)).HeroHeight, 3);

    [Fact]
    public void View_sizes_follow_the_rules() => Sta.Run(() =>
    {
        var view = new ApiItemView("Title", null, "", Solid(Info));
        Assert.Equal(new Size(300, 36), view.CompactSize);
        Assert.Equal(new Size(400, 76), view.ExpandedSize);

        var layoutChanges = 0;
        view.LayoutChanged += () => layoutChanges++;
        view.SetContent(new ApiItemContent { Title = "T", Body = "Body", ProgressStyle = ProgressStyle.Ring });
        view.SetProgress(0.42);
        Assert.Equal(new Size(360, 36), view.CompactSize);
        Assert.Equal(400, view.ExpandedSize.Width);
        Assert.True(layoutChanges > 0);

        view.SetContent(new ApiItemContent { Title = "T", Hero = Picture(200, 100) });
        Assert.True(view.IsLarge);
        Assert.Equal(520, view.ExpandedSize.Width);
        Assert.InRange(view.ExpandedSize.Height, 260, 320);
        Assert.Equal(Visibility.Visible, Find<Grid>(view, "LargeLayout").Visibility);
        Assert.Equal(Visibility.Collapsed, Find<Grid>(view, "OpenLayout").Visibility);
    });

    [Fact]
    public void Long_title_ends_in_an_ellipsis_without_widening_the_notch() => Sta.Run(() =>
    {
        var view = new ApiItemView(new string('x', 300), null, "", Solid(Info));
        Assert.Equal(new Size(300, 36), view.CompactSize);
        Assert.Equal(TextWrapping.NoWrap, view.CompactTitle.TextWrapping);
        Assert.Equal(TextTrimming.CharacterEllipsis, view.CompactTitle.TextTrimming);
        Assert.Equal(TextWrapping.NoWrap, Find<TextBlock>(view, "OpenTitle").TextWrapping);
    });

    [Fact]
    public void A_long_body_takes_two_lines_and_a_short_one_none_extra() => Sta.Run(() =>
    {
        var view = new ApiItemView("T", "short", "", Solid(Info));
        Assert.Equal(76, view.ExpandedSize.Height);
        view.SetContent("T", string.Join(' ', Enumerable.Repeat("a fairly long body text", 12)), "", Solid(Info), null);
        Assert.Equal(84, view.ExpandedSize.Height);
    });

    // ---- slots ----

    [Fact]
    public void Image_beats_icon_as_a_rounded_square() => Sta.Run(() =>
    {
        var view = new ApiItemView("GitHub", null, "", Solid(Info), Picture(4, 4));
        Assert.IsType<ImageBrush>(view.CompactBadge.Background);
        Assert.Equal(new CornerRadius(6), view.CompactBadge.CornerRadius);
        Assert.Equal(Visibility.Collapsed, view.CompactGlyph.Visibility);
        var open = Find<Border>(view, "OpenBadge");
        Assert.Equal(Stretch.UniformToFill, Assert.IsType<ImageBrush>(open.Background).Stretch);
        Assert.Equal(new CornerRadius(12), open.CornerRadius);
    });

    [Fact]
    public void Icon_sits_on_an_accent_circle_in_a_readable_colour() => Sta.Run(() =>
    {
        var view = new ApiItemView("T", null, "", Solid(Info));
        Assert.Equal(new CornerRadius(12), view.CompactBadge.CornerRadius);
        Assert.Equal(Info, Assert.IsType<SolidColorBrush>(view.CompactBadge.Background).Color);
        Assert.Equal(Colors.White, ((SolidColorBrush)view.CompactGlyph.Foreground).Color);
        Assert.Equal(new CornerRadius(24), Find<Border>(view, "OpenBadge").CornerRadius);

        view.SetContent("T", null, "", Solid(Color.FromRgb(0xFF, 0xD6, 0x0A)), null); // yellow: dark glyph
        Assert.NotEqual(Colors.White, ((SolidColorBrush)view.CompactGlyph.Foreground).Color);
    });

    [Fact]
    public void Emoji_icon_uses_the_emoji_text() => Sta.Run(() =>
    {
        var view = new ApiItemView("T", null, "🤖", Solid(Info));
        Assert.Equal(Visibility.Visible, view.CompactEmoji.Visibility);
        Assert.Equal(Visibility.Collapsed, view.CompactGlyph.Visibility);
        Assert.Equal("🤖", view.CompactEmoji.Text);
    });

    [Fact]
    public void Title_image_hides_the_text_but_keeps_it_for_screen_readers() => Sta.Run(() =>
    {
        var view = new ApiItemView();
        view.SetContent(new ApiItemContent { Title = "Charging", TitleImage = Picture(80, 10) });
        Assert.Equal(Visibility.Collapsed, view.CompactTitle.Visibility);
        Assert.Equal(Visibility.Visible, view.CompactTitleImage.Visibility);
        Assert.Equal(16, view.CompactTitleImage.Height);
        Assert.Equal(160, view.CompactTitleImage.MaxWidth);
        Assert.Equal(Stretch.Uniform, view.CompactTitleImage.Stretch);
        Assert.Equal("Charging", AutomationProperties.GetName(view.CompactTitleImage));
        Assert.Equal("Charging", AutomationProperties.GetName(view));

        var open = Find<Image>(view, "OpenTitleImage");
        Assert.Equal(22, open.Height);
        Assert.Equal(Visibility.Visible, open.Visibility);
        Assert.Equal(Visibility.Collapsed, Find<TextBlock>(view, "OpenTitle").Visibility);
        Assert.Equal("Charging", Find<TextBlock>(view, "OpenTitle").Text);
    });

    [Fact]
    public void Important_shows_the_caption_in_the_accent() => Sta.Run(() =>
    {
        var view = new ApiItemView();
        var caption = Find<TextBlock>(view, "OpenCaption");
        Assert.Equal(Visibility.Collapsed, caption.Visibility);
        view.SetContent(new ApiItemContent { Title = "Deploy failed", Important = true, Accent = Solid(Colors.Red) });
        Assert.Equal(Visibility.Visible, caption.Visibility);
        Assert.Equal("IMPORTANT", caption.Text);
        Hosted(view, Island);
        Assert.Equal(Island, ((SolidColorBrush)caption.Foreground).Color);
    });

    [Fact]
    public void Body_shows_only_when_sent() => Sta.Run(() =>
    {
        var view = new ApiItemView("T", null, "", Solid(Info));
        Assert.Equal(Visibility.Collapsed, Find<FrameworkElement>(view, "OpenBody").Visibility);
        view.SetContent("T", "model.bin", "", Solid(Info), null);
        Assert.Equal(Visibility.Visible, Find<FrameworkElement>(view, "OpenBody").Visibility);
    });

    [Fact]
    public void Notification_has_no_value_or_bar_but_a_countdown() => Sta.Run(() =>
    {
        var view = new ApiItemView("T", null, "", Solid(Info));
        view.StartCountdown(TimeSpan.FromSeconds(5));
        Assert.Null(view.Bubble);
        Assert.Equal(Visibility.Collapsed, Find<FrameworkElement>(view, "OpenValue").Visibility);
        Assert.Equal(Visibility.Collapsed, Find<FrameworkElement>(view, "OpenProgress").Visibility);
        Assert.Equal(Visibility.Visible, Find<Border>(view, "Countdown").Visibility);
        Hosted(view, Island);
        Assert.Equal(Island, ((SolidColorBrush)Find<Border>(view, "Countdown").Background).Color);
    });

    [Fact]
    public void Progress_shows_value_bar_and_bar_icon() => Sta.Run(() =>
    {
        var view = new ApiItemView();
        view.SetContent(new ApiItemContent { Title = "Downloading", Accent = Solid(Info), BarIcon = new ApiIcon("") });
        view.SetProgress(0.426);
        Assert.Equal("42%", view.CompactValue.Text);
        Assert.Equal("42%", Find<TextBlock>(view, "OpenValue").Text);
        Assert.Equal(Visibility.Visible, view.CompactBar.Visibility);
        Assert.Equal(Visibility.Collapsed, view.CompactRing.Visibility);
        Assert.Equal(0.426, Find<ApiBar>(view, "OpenBar").Value, 3);
        Assert.Equal(Visibility.Visible, Find<ContentPresenter>(view, "OpenBarIcon").Visibility);
        Assert.NotNull(view.Bubble);
    });

    [Fact]
    public void Ring_replaces_the_compact_bar() => Sta.Run(() =>
    {
        var view = new ApiItemView();
        view.SetContent(new ApiItemContent { Title = "Charging", ProgressStyle = ProgressStyle.Ring });
        view.SetProgress(0.45);
        Assert.Equal(Visibility.Visible, view.CompactRing.Visibility);
        Assert.Equal(Visibility.Collapsed, view.CompactBar.Visibility);
        Assert.Equal(0.45, view.CompactRing.Value, 3);

        view.SetIndeterminate("12 MB"); // no known total: the sliding bar, never a ring
        Assert.Equal(Visibility.Collapsed, view.CompactRing.Visibility);
        Assert.Equal(Visibility.Visible, view.CompactBusy.Visibility);
        Assert.Equal("12 MB", view.CompactValue.Text);
        Assert.Equal(300, view.CompactSize.Width);
    });

    [Fact]
    public void Stats_fill_the_figures_and_the_second_takes_the_accent() => Sta.Run(() =>
    {
        var view = new ApiItemView();
        view.SetContent(new ApiItemContent
        {
            Title = "Charging",
            Accent = Solid(Green),
            Stats = [new ApiStat("490", "km", "3h left"), new ApiStat("45%", null, "charged", new ApiIcon("⚡"))],
        });
        Assert.True(view.IsLarge);
        Assert.Equal("490", Find<TextBlock>(view, "Stat1Value").Text);
        Assert.Equal("KM", Find<TextBlock>(view, "Stat1Unit").Text);
        Assert.Equal("3h left", Find<TextBlock>(view, "Stat1Label").Text);
        Hosted(view, Island);
        Assert.Equal(Island, ((SolidColorBrush)Find<TextBlock>(view, "Stat2Value").Foreground).Color);
        Assert.NotEqual(Island, (Find<TextBlock>(view, "Stat1Value").Foreground as SolidColorBrush)?.Color);
        Assert.Equal(Visibility.Collapsed, Find<TextBlock>(view, "Stat2Unit").Visibility);
        Assert.Equal(Visibility.Visible, Find<ContentPresenter>(view, "Stat2Icon").Visibility);
        Assert.Equal(Visibility.Collapsed, Find<Image>(view, "Hero").Visibility);
    });

    [Fact]
    public void Hero_is_fitted_never_cropped() => Sta.Run(() =>
    {
        var view = new ApiItemView();
        view.SetContent(new ApiItemContent { Title = "T", Hero = Picture(800, 200) });
        var hero = Find<Image>(view, "Hero");
        Assert.Equal(Visibility.Visible, hero.Visibility);
        Assert.Equal(Stretch.Uniform, hero.Stretch);
        Assert.Equal(440, hero.MaxWidth);
        Assert.True(hero.MaxHeight <= 160);
        Assert.Equal(VerticalAlignment.Bottom, hero.VerticalAlignment);
    });

    private static NotifyImage Animated()
    {
        var a = Picture(8, 4).Still;
        var b = Picture(8, 4).Still;
        return new NotifyImage(a, [a, b], [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100)]);
    }

    [Fact]
    public void Progress_updates_do_not_restart_animated_pictures() => Sta.Run(() =>
    {
        var gif = Animated();
        var view = new ApiItemView();
        view.SetContent(new ApiItemContent { Title = "T", Image = gif, Hero = gif });
        view.SetProgress(0.1);
        var hero = Find<Image>(view, "Hero");
        Assert.True(hero.HasAnimatedProperties);
        var badge = view.CompactBadge.Background;
        var marker = Picture(2, 2).Still;
        hero.Source = marker; // the base value under the animation: untouched unless the hero is set up again

        view.SetProgress(0.2);
        view.SetContent(view.Item with { Title = "T2" });
        Assert.Same(badge, view.CompactBadge.Background);
        Assert.Same(marker, hero.GetAnimationBaseValue(Image.SourceProperty));

        var other = Animated(); // a new picture starts over
        view.SetContent(view.Item with { Image = other, Hero = other });
        Assert.NotSame(badge, view.CompactBadge.Background);
        Assert.Same(other.Still, hero.GetAnimationBaseValue(Image.SourceProperty));
    });

    // ---- accent ----

    [Fact]
    public void Accent_is_exposed_and_announced_when_it_changes() => Sta.Run(() =>
    {
        var view = new ApiItemView();
        Assert.Equal(Info, view.Accent); // nothing sent: Info blue
        var changes = 0;
        view.AccentChanged += () => changes++;

        view.SetContent(new ApiItemContent { Title = "T", Accent = Solid(Colors.Red) });
        Assert.Equal(Colors.Red, view.Accent);
        Assert.Equal(1, changes);
        view.SetContent(new ApiItemContent { Title = "T2", Accent = Solid(Colors.Red) });
        Assert.Equal(1, changes); // same colour: no event

        view.SetDone();
        Assert.Equal(Green, view.Accent);
        Assert.Equal("", view.CompactGlyph.Text); // green check in the badge
        Assert.Equal(Green, ((SolidColorBrush)view.CompactBadge.Background).Color);
        view.ClearDone();
        Assert.Equal(Colors.Red, view.Accent);
        Assert.Equal(3, changes);
    });

    [Fact]
    public void Accent_text_bars_and_glyphs_follow_the_islands_readable_accent() => Sta.Run(() =>
    {
        // A near-black sender colour would vanish on a dark island: everything drawn on the capsule takes AccentActive
        // instead; only the badge fill keeps the raw colour, with a glyph picked to read on it.
        var dark = Color.FromRgb(0x10, 0x10, 0x20);
        var view = new ApiItemView();
        view.SetContent(new ApiItemContent { Title = "Build", Accent = Solid(dark), BarIcon = new ApiIcon("\uE896") });
        view.SetProgress(0.5);
        var host = Hosted(view, Island);
        view.SetExpanded(false);
        host.UpdateLayout();

        Assert.Equal(Island, view.CompactBar.Foreground is SolidColorBrush b ? b.Color : default);
        Assert.Equal(Island, ((SolidColorBrush)view.CompactValue.Foreground).Color);
        Assert.Equal(Island, ((SolidColorBrush)Find<TextBlock>(view, "OpenValue").Foreground).Color);
        Assert.Equal(Island, ((SolidColorBrush)Find<ApiBar>(view, "OpenBar").Foreground).Color);
        var barIcon = Assert.IsAssignableFrom<TextBlock>(Find<ContentPresenter>(view, "OpenBarIcon").Content);
        Assert.Equal(Island, ((SolidColorBrush)barIcon.Foreground).Color);
        Assert.Equal(dark, ((SolidColorBrush)view.CompactBadge.Background).Color);
        Assert.Equal(Colors.White, ((SolidColorBrush)view.CompactGlyph.Foreground).Color);

        // Done: the island hands over its green; the view follows without being re-rendered.
        host.Resources[ApiItemView.AccentKey] = Solid(Green);
        Assert.Equal(Green, ((SolidColorBrush)view.CompactValue.Foreground).Color);
    });

    [Fact]
    public void Bubble_turns_green_when_the_progress_is_done() => Sta.Run(() =>
    {
        var view = new ApiItemView();
        view.SetContent(new ApiItemContent { Title = "T", Accent = Solid(Colors.Red) });
        view.SetProgress(0.5);
        Assert.Equal(Colors.Red, ((SolidColorBrush)view.Bubble!.Accent).Color);
        var changes = 0;
        view.BubbleChanged += () => changes++;

        view.SetProgress(0.6); // same colour: the bubble needn't refresh
        Assert.Equal(0, changes);
        view.SetDone();
        Assert.True(changes > 0);
        Assert.Equal(Green, ((SolidColorBrush)view.Bubble!.Accent).Color);

        changes = 0;
        view.ClearDone();
        Assert.True(changes > 0);
        Assert.Equal(Colors.Red, ((SolidColorBrush)view.Bubble!.Accent).Color);
    });

    [Fact]
    public void Done_check_replaces_an_image_badge() => Sta.Run(() =>
    {
        var view = new ApiItemView("T", null, "", Solid(Info), Picture(4, 4));
        view.SetDone();
        Assert.IsType<SolidColorBrush>(view.CompactBadge.Background);
        Assert.Equal(Visibility.Visible, view.CompactGlyph.Visibility);
    });

    // ---- providers ----

    [Fact]
    public void Notifier_defaults_to_info_blue_and_the_bell() => Sta.Run(() =>
    {
        var activities = new ActivityManager();
        new Notifier(activities).Show(new ApiItemContent { Important = true });
        var view = Assert.IsType<ApiItemView>(activities.Current!.View);
        Assert.Equal(Info, view.Accent);
        Assert.Equal("Notification", view.Item.Title);
        Assert.Equal("", view.CompactGlyph.Text);
        Assert.True(activities.Current.Important);
        Assert.True(activities.Current.AutoExpand);
    });

    [Fact]
    public void Notifier_shorthand_still_works() => Sta.Run(() =>
    {
        var activities = new ActivityManager();
        new Notifier(activities).Show("Timer done", null, "", Solid(Colors.Orange), 6);
        var view = Assert.IsType<ApiItemView>(activities.Current!.View);
        Assert.Equal(Colors.Orange, view.Accent);
        Assert.Equal("Timer done", view.Item.Title);
        Assert.False(activities.Current.Important);
    });

    [Fact]
    public void Progress_updates_in_place_and_keeps_unsent_fields() => Sta.Run(() =>
    {
        var activities = new ActivityManager();
        var progress = new ProgressProvider(activities);
        progress.Update("ev", new ApiItemContent { Title = "Charging", ProgressStyle = ProgressStyle.Ring, Stats = [new ApiStat("490")] }, 45);
        var view = Assert.IsType<ApiItemView>(activities.Current!.View);
        Assert.Equal(Info, view.Accent); // default colour is Info blue now
        Assert.Equal(360, view.CompactSize.Width);
        Assert.True(view.IsLarge);

        progress.Update("ev", new ApiItemContent(), 50); // same id, nothing but the value
        Assert.Same(view, activities.Current!.View);
        Assert.Equal("Charging", view.Item.Title);
        Assert.Equal(ProgressStyle.Ring, view.Item.ProgressStyle);
        Assert.Equal("50%", view.CompactValue.Text);

        progress.Update("ev", "Charging", null, null, "#FF3B30", null, 100); // shorthand; 100 finishes in green
        Assert.Equal(Green, view.Accent);
        progress.Dismiss("ev");
        Assert.Null(activities.Current);
    });

    [Fact]
    public void Progress_with_an_invalid_colour_keeps_the_previous_one() => Sta.Run(() =>
    {
        var activities = new ActivityManager();
        var progress = new ProgressProvider(activities);
        progress.Update("x", null, null, null, "#FF3B30", null, 10);
        progress.Update("x", null, null, null, "nope", null, 20);
        Assert.Equal(Color.FromRgb(0xFF, 0x3B, 0x30), ((ApiItemView)activities.Current!.View).Accent);
    });
}
