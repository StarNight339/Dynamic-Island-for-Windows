using System.IO;
using System.Text.Json;
using System.Windows.Media;
using DynamicIsland.Core;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class ApiParsingTests
{
    // 1x1 PNG.
    private const string Png =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    private static ApiItemRequest Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return ApiItemRequest.Parse(doc.RootElement);
    }

    private static ApiItemRequest ParseNotify(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return ApiItemRequest.ParseNotify(doc.RootElement);
    }

    [Fact]
    public void Old_notify_payload_keeps_its_defaults()
    {
        var r = ParseNotify("""{"title":"Build passed","body":"All 42 tests green","color":"#34C759"}""");
        Assert.Equal("Build passed", r.Title);
        Assert.Equal("All 42 tests green", r.Body);
        Assert.Equal("#34C759", r.Color);
        Assert.Equal("\uEA8F", r.Icon);
        Assert.Equal(5, r.Duration);
        Assert.Null(r.Important);
        Assert.Null(r.TitleImage);
        Assert.Null(r.Hero);
        Assert.Null(r.Stats);
        Assert.Null(r.BarIcon);
        Assert.Null(r.ProgressStyle);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"title":42,"icon":false,"duration":"soon"}""")]
    public void Missing_or_mistyped_notify_fields_use_the_defaults(string json)
    {
        var r = ParseNotify(json);
        Assert.Equal("Notification", r.Title);
        Assert.Equal("\uEA8F", r.Icon);
        Assert.Equal(5, r.Duration);
        Assert.Null(r.Body);
    }

    [Fact]
    public void Message_is_an_alias_for_body() => Assert.Equal("hi", Parse("""{"message":"hi"}""").Body);

    [Fact]
    public void Progress_fields_are_left_null_so_updates_keep_previous_values()
    {
        var r = Parse("""{"progress":"42"}""");
        Assert.Equal(42, r.Progress);
        Assert.Equal("default", r.Id);
        Assert.Null(r.Title);
        Assert.Null(r.Icon);
        Assert.Null(r.Color);
        Assert.False(r.Dismiss);
        Assert.True(Parse("""{"id":"dl","dismiss":true}""") is { Id: "dl", Dismiss: true });
    }

    [Fact]
    public void Long_title_is_kept_whole_for_the_view_to_trim()
    {
        var title = new string('x', 500);
        Assert.Equal(title, ParseNotify($$"""{"title":"{{title}}"}""").Title);
    }

    [Fact]
    public void New_fields_are_parsed()
    {
        var r = Parse("""
            {"id":"ev","title":"Charging","titleImage":"C:/icons/wordmark.png","hero":"C:/pictures/car.png",
             "progress":45,"progressStyle":"ring","barIcon":"\uE945",
             "stats":[{"value":"490","unit":"km","label":"3h left","icon":"⚡"},{"value":45,"label":"charged"}]}
            """);
        Assert.Equal("C:/icons/wordmark.png", r.TitleImage);
        Assert.Equal("C:/pictures/car.png", r.Hero);
        Assert.Equal(ProgressStyle.Ring, r.ProgressStyle);
        Assert.Equal("\uE945", r.BarIcon);
        Assert.NotNull(r.Stats);
        Assert.Equal(2, r.Stats.Count);
        Assert.Equal(new ApiStatRequest("490", "km", "3h left", "⚡"), r.Stats[0]);
        Assert.Equal(new ApiStatRequest("45", null, "charged", null), r.Stats[1]); // numbers become text
    }

    [Fact]
    public void Only_two_stats_are_used()
    {
        var r = Parse("""{"stats":[{"value":"1"},{"value":"2"},{"value":"3"},{"value":"4"}]}""");
        Assert.Equal(["1", "2"], r.Stats!.Select(s => s.Value));
    }

    [Theory]
    [InlineData("""{"stats":"490 km"}""")]
    [InlineData("""{"stats":{"value":"490"}}""")]
    [InlineData("""{"stats":42}""")]
    [InlineData("""{"stats":null}""")]
    public void Stats_that_are_not_an_array_are_ignored(string json) => Assert.Null(Parse(json).Stats);

    [Fact]
    public void Bad_stat_entries_are_skipped_and_do_not_count()
    {
        var r = Parse("""{"stats":["x",{"unit":"km"},{"value":true},{"value":" "},{"value":"7","unit":3,"label":[]},{"value":"8"},{"value":"9"}]}""");
        Assert.Equal([new ApiStatRequest("7", null, null, null), new ApiStatRequest("8", null, null, null)], r.Stats);
    }

    [Theory]
    [InlineData("""{"progressStyle":"ring"}""", ProgressStyle.Ring)]
    [InlineData("""{"progressStyle":" RING "}""", ProgressStyle.Ring)]
    [InlineData("""{"progressStyle":"bar"}""", ProgressStyle.Bar)]
    [InlineData("""{"progressStyle":"donut"}""", ProgressStyle.Bar)]
    [InlineData("""{"progressStyle":""}""", ProgressStyle.Bar)]
    [InlineData("""{"progressStyle":1}""", null)]
    [InlineData("{}", null)]
    public void Progress_style_unknown_is_a_bar(string json, ProgressStyle? expected) =>
        Assert.Equal(expected, Parse(json).ProgressStyle);

    [Theory]
    [InlineData("""{"titleImage":7,"hero":{},"barIcon":[]}""")]
    [InlineData("""{"titleImage":null,"hero":false,"barIcon":1}""")]
    public void Picture_fields_of_the_wrong_type_are_ignored(string json)
    {
        var r = Parse(json);
        Assert.Null(r.TitleImage);
        Assert.Null(r.Hero);
        Assert.Null(r.BarIcon);
    }

    [Theory]
    [InlineData("""{"priority":"high"}""", true)]
    [InlineData("""{"priority":"Critical"}""", true)]
    [InlineData("""{"priority":2}""", true)]
    [InlineData("""{"important":true}""", true)]
    [InlineData("""{"priority":"low"}""", false)]
    [InlineData("""{"priority":"normal"}""", false)]
    [InlineData("""{"priority":1}""", false)]
    [InlineData("""{"important":false}""", false)]
    [InlineData("""{"important":false,"priority":"high"}""", true)] // either one saying so is enough
    [InlineData("{}", null)] // not sent: a progress update keeps what it had
    [InlineData("""{"important":"yes","priority":[]}""", null)]
    public void Priority_sets_the_important_caption_flag(string json, bool? important)
    {
        Assert.Equal(important, ParseNotify(json).Important);
        Assert.Equal(important, Parse(json).Important);
    }

    [Theory]
    [InlineData("\uE945", false)]
    [InlineData("⚡", false)]
    [InlineData("🔋", false)]
    [InlineData("EV", false)]
    [InlineData("C:/icons/bolt.png", true)]
    [InlineData(@"C:\icons\bolt.png", true)]
    [InlineData("bolt.png", true)]
    [InlineData("https://example.com/bolt.png", true)]
    [InlineData("data:image/png;base64,AAAA", true)]
    [InlineData("http://example.com/icon", true)] // a URL needs no extension
    [InlineData(@"\\server\share\bolt", true)] // UNC
    [InlineData(@"C:\icons\bolt", true)]
    [InlineData("file:///C:/icons/bolt.png", true)]
    [InlineData("BOLT.PNG", true)]
    [InlineData("photo.webp", true)]
    [InlineData("v1.2", false)] // text with a dot or slash stays text
    [InlineData("1/2", false)]
    [InlineData("3.5 GB", false)]
    [InlineData(@"a\b", false)]
    [InlineData("notes.txt", false)]
    public void Icon_fields_tell_glyphs_from_picture_sources(string source, bool picture) =>
        Assert.Equal(picture, ApiItemRequest.LooksLikeImageSource(source));

    [Fact]
    public void Default_accent_is_info_blue() => Sta.Run(() =>
    {
        // Without the app's resources (as in tests) the fallback is the same colour as the AccentInfo token.
        var brush = Assert.IsType<SolidColorBrush>(ApiItem.DefaultAccent);
        Assert.Equal(Color.FromRgb(0x0A, 0x84, 0xFF), brush.Color);
        Assert.Equal("AccentInfo", ApiItem.DefaultAccentKey);
    });

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a colour")]
    public void Missing_or_bad_colour_leaves_the_accent_unset(string? color) => Assert.Null(ApiItem.ParseAccent(color));

    [Fact]
    public async Task Load_turns_sources_into_pictures_and_keeps_text()
    {
        var path = Path.Combine(Path.GetTempPath(), $"di-api-{Guid.NewGuid():N}.png");
        await File.WriteAllBytesAsync(path, Convert.FromBase64String(Png[(Png.IndexOf(',') + 1)..]));
        try
        {
            var r = Parse($$"""
                {"title":"T","color":"#FF3B30","image":"{{Png}}","titleImage":{{JsonSerializer.Serialize(path)}},
                 "hero":"{{Png}}","barIcon":"{{Png}}","progressStyle":"ring",
                 "stats":[{"value":"1","icon":"⚡"},{"value":"2","icon":"C:/does/not/exist.png"}]}
                """);
            var c = await r.LoadAsync();
            Assert.Equal("T", c.Title);
            Assert.Equal(Color.FromRgb(0xFF, 0x3B, 0x30), Assert.IsType<SolidColorBrush>(c.Accent).Color);
            Assert.NotNull(c.Image);
            Assert.NotNull(c.TitleImage);
            Assert.NotNull(c.Hero);
            Assert.True(c.Hero.Still.IsFrozen); // loaded off the UI thread, handed over frozen
            Assert.NotNull(c.BarIcon?.Image);
            Assert.Equal(ProgressStyle.Ring, c.ProgressStyle);
            Assert.True(c.IsLarge);
            Assert.Equal("⚡", c.Stats![0].Icon?.Glyph);
            Assert.Null(c.Stats[1].Icon); // a picture that fails to load is dropped, the figure stays
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Bad_pictures_fall_back_without_failing()
    {
        var c = await Parse("""{"image":"C:/nope.png","titleImage":"C:/nope.png","hero":"C:/nope.png","barIcon":"C:/nope.png"}""")
            .LoadAsync();
        Assert.Null(c.Image);
        Assert.Null(c.TitleImage);
        Assert.Null(c.Hero);
        Assert.Null(c.BarIcon);
        Assert.False(c.IsLarge);
        Assert.Null(c.Accent);
    }

    [Fact]
    public void Update_keeps_fields_it_does_not_send()
    {
        var first = new ApiItemContent { Title = "A", Body = "b", Icon = "i", ProgressStyle = ProgressStyle.Ring, Stats = [new ApiStat("1")] };
        var next = new ApiItemContent { Body = "c" }.Over(first);
        Assert.Equal("A", next.Title);
        Assert.Equal("c", next.Body);
        Assert.Equal("i", next.Icon);
        Assert.Equal(ProgressStyle.Ring, next.ProgressStyle);
        Assert.Same(first.Stats, next.Stats);
    }

    [Fact]
    public void Update_can_clear_important_but_not_by_leaving_it_out()
    {
        var first = new ApiItemContent { Title = "Deploy", Important = true };
        Assert.True(new ApiItemContent { Body = "50%" }.Over(first).Important); // not sent: kept
        Assert.False(new ApiItemContent { Important = false }.Over(first).Important); // "normal" / false: cleared
        Assert.True(new ApiItemContent { Important = true }.Over(new ApiItemContent()).Important);
    }

    [Fact]
    public async Task Progress_update_with_normal_priority_drops_the_caption()
    {
        var high = await Parse("""{"title":"Deploy","priority":"high"}""").LoadAsync();
        var unsent = await Parse("""{"progress":20}""").LoadAsync();
        var normal = await Parse("""{"priority":"normal"}""").LoadAsync();
        Sta.Run(() =>
        {
            var activities = new ActivityManager();
            var progress = new DynamicIsland.Providers.ProgressProvider(activities);
            progress.Update("deploy", high, 10);
            var view = (DynamicIsland.Views.ApiItemView)activities.Current!.View;
            Assert.Equal(true, view.Item.Important);
            Assert.True(activities.Current.Important); // breaks through a hidden island...
            Assert.True(activities.Current.AutoExpand); // ...and opens, like an important notification
            Assert.False(IslandVisibility.ShouldHide(userHidden: true, fullscreen: false, activities.Current));
            progress.Update("deploy", unsent, 20);
            Assert.Equal(true, view.Item.Important);
            Assert.True(activities.Current!.Important);
            progress.Update("deploy", normal, 30);
            Assert.Equal(false, view.Item.Important);
            Assert.Same(view, activities.Current!.View); // same view, edited in place
            Assert.False(activities.Current.Important);
            Assert.False(activities.Current.AutoExpand);
            Assert.True(IslandVisibility.ShouldHide(userHidden: true, fullscreen: false, activities.Current));
        });
    }

    [Fact]
    public void Progress_turning_important_raises_current_changed() => Sta.Run(() =>
    {
        var activities = new ActivityManager();
        var progress = new DynamicIsland.Providers.ProgressProvider(activities);
        progress.Update("deploy", new ApiItemContent { Title = "Deploy" }, 10);
        Assert.False(activities.Current!.Important);
        Assert.False(activities.Current.AutoExpand);

        var changes = 0;
        activities.CurrentChanged += () => changes++;
        progress.Update("deploy", new ApiItemContent(), 20); // nothing about importance: same activity
        Assert.Equal(0, changes);
        progress.Update("deploy", new ApiItemContent { Important = true }, 30);
        Assert.Equal(1, changes); // the island re-renders: shows through a hide and opens
        Assert.True(activities.Current!.Important);
        Assert.True(activities.Current.AutoExpand);
        progress.Update("deploy", new ApiItemContent { Important = false }, 40);
        Assert.Equal(2, changes);
        Assert.False(activities.Current!.Important);
    });

    [Fact]
    public void Large_layout_only_with_a_hero_or_figures()
    {
        Assert.False(new ApiItemContent().IsLarge);
        Assert.False(new ApiItemContent { Stats = [] }.IsLarge);
        Assert.True(new ApiItemContent { Stats = [new ApiStat("1")] }.IsLarge);
    }
}
