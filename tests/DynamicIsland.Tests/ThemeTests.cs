using System.Windows.Media;
using DynamicIsland.Core;
using DynamicIsland.Core.Settings;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class ThemeTests
{
    [Theory]
    [InlineData("#FF5F6D", 0xFF, 0x5F, 0x6D)]
    [InlineData("ff5f6d", 0xFF, 0x5F, 0x6D)]
    [InlineData("  #000000 ", 0, 0, 0)]
    [InlineData("White", 0xFF, 0xFF, 0xFF)]
    public void Parses_colours(string text, byte r, byte g, byte b)
    {
        var c = ThemeManager.ParseColor(text, Colors.Magenta);
        Assert.Equal((r, g, b), (c.R, c.G, c.B));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("not a colour")]
    [InlineData("#12")]
    public void Bad_colours_fall_back(string? text) =>
        Assert.Equal(Colors.Magenta, ThemeManager.ParseColor(text, Colors.Magenta));

    [Fact]
    public void Hex_round_trips() =>
        Assert.Equal("#2EE6D6", ThemeManager.ToHex(ThemeManager.ParseColor("#2ee6d6", Colors.Black)));

    [Fact]
    public void Luminance_spans_black_to_white()
    {
        Assert.Equal(0, ThemeManager.Luminance(Colors.Black), 3);
        Assert.Equal(1, ThemeManager.Luminance(Colors.White), 3);
    }

    [Theory]
    [InlineData("#000000", false)] // default island: white text
    [InlineData("#1C1C1E", false)]
    [InlineData("#F5F5F7", true)]  // Light preset: dark text
    [InlineData("#FFC371", true)]  // light orange: dark reads better
    [InlineData("#2A1533", false)] // dusky purple: white
    public void Text_colour_goes_with_the_better_contrast(string background, bool dark) =>
        Assert.Equal(dark, ThemeManager.PrefersDarkText(ThemeManager.ParseColor(background, Colors.Black)));

    [Fact]
    public void Contrast_ratio_matches_wcag()
    {
        Assert.Equal(21, ThemeManager.Contrast(Colors.Black, Colors.White), 1);
        Assert.Equal(1, ThemeManager.Contrast(Colors.Red, Colors.Red), 3);
    }

    [Theory]
    [InlineData("#FF9F0A", "#F5F5F7")] // orange timer on the Light theme
    [InlineData("#34C759", "#FFFFFF")] // green on white
    [InlineData("#1B2A6B", "#0A0F24")] // dark blue accent on Midnight
    public void Accents_are_nudged_to_three_to_one(string accent, string surface)
    {
        var a = ThemeManager.ParseColor(accent, Colors.Black);
        var s = ThemeManager.ParseColor(surface, Colors.Black);
        Assert.True(ThemeManager.Contrast(a, s) < 3); // unreadable as chosen
        var fixedAccent = ThemeManager.EnsureContrast(a, s);
        Assert.True(ThemeManager.Contrast(fixedAccent, s) >= 3);
        Assert.NotEqual(Colors.Black, fixedAccent); // still a colour, not just black / white
        Assert.NotEqual(Colors.White, fixedAccent);
    }

    [Fact]
    public void Readable_accents_are_left_alone()
    {
        var accent = ThemeManager.ParseColor("#D97757", Colors.Black);
        Assert.Equal(accent, ThemeManager.EnsureContrast(accent, Colors.Black));
    }

    [Theory]
    [InlineData("Glass", false)]       // dark tint: white text
    [InlineData("Glass Light", true)]  // light tint: dark text
    [InlineData("Midnight", false)]
    [InlineData("Aurora", false)]
    [InlineData("Sunset", false)]
    [InlineData("Light", true)]
    public void Every_preset_has_readable_text(string preset, bool darkText)
    {
        var t = new ThemeSettings();
        Assert.True(ThemePresets.Apply(preset, t));
        var background = ThemeManager.ParseColor(t.Background, Colors.Black);
        var surface = t.Effect switch
        {
            ThemeEffects.Glass => ThemeManager.GlassSurface(background, t.Opacity / 100.0),
            ThemeEffects.Gradient => ThemeManager.Mix(background, ThemeManager.ParseColor(t.GradientTo, background), 0.5),
            ThemeEffects.Mesh => ThemeManager.MeshSurface(background, t.MeshColors.Select(c => ThemeManager.ParseColor(c, Colors.Black)).ToList()),
            _ => background,
        };
        Assert.Equal(darkText, ThemeManager.PrefersDarkText(surface));
        var ink = darkText ? Color.FromRgb(0x1C, 0x1C, 0x1E) : Colors.White;
        Assert.True(ThemeManager.Contrast(ink, surface) >= 4.5, $"{preset}: text contrast {ThemeManager.Contrast(ink, surface):F1}");
    }

    [Theory]
    [InlineData("Acrylic", "Glass")] // older saved themes carry over
    [InlineData("Glass", "Glass")]
    [InlineData("Nope", "Solid")]
    [InlineData(null, "Solid")]
    public void Effects_are_normalized(string? saved, string expected) =>
        Assert.Equal(expected, ThemeEffects.Normalize(saved));

    [Fact]
    public void Defaults_match_the_original_look()
    {
        var t = new ThemeSettings();
        Assert.Equal(("Dark", ThemeEffects.Solid, "#000000", 100), (t.Preset, t.Effect, t.Background, t.Opacity));
        Assert.Equal((100, 36, ""), (t.Scale, t.CornerRadius, t.Font));
        Assert.Equal("#D97757", t.Accent);
    }

    [Fact]
    public void Presets_set_the_look_but_keep_size_corners_and_font()
    {
        var t = new ThemeSettings { Scale = 120, CornerRadius = 20, Font = "Bahnschrift" };

        Assert.True(ThemePresets.Apply("Glass", t));

        Assert.Equal(("Glass", ThemeEffects.Glass, "#000000", 60), (t.Preset, t.Effect, t.Background, t.Opacity));
        Assert.Equal((120, 20, "Bahnschrift"), (t.Scale, t.CornerRadius, t.Font));
    }

    [Fact]
    public void Aurora_sets_four_slow_animated_colours()
    {
        var t = new ThemeSettings();
        ThemePresets.Apply("Aurora", t);
        Assert.Equal(ThemeEffects.Mesh, t.Effect);
        Assert.Equal(4, t.MeshColors.Count);
        Assert.True(t.AnimateColors);
    }

    [Fact]
    public void Switching_presets_clears_the_previous_extras()
    {
        var t = new ThemeSettings { Texture = true, Orange = "#123456" };
        ThemePresets.Apply("Light", t);
        Assert.NotEqual(new ThemeSettings().Accent, t.Accent); // Light has its own, darker accent

        ThemePresets.Apply("Dark", t);
        Assert.False(t.Texture);
        Assert.Equal(new ThemeSettings().Accent, t.Accent);
        Assert.Equal(new ThemeSettings().Orange, t.Orange);
    }

    [Fact]
    public void Unknown_preset_changes_nothing()
    {
        var t = new ThemeSettings();
        Assert.False(ThemePresets.Apply("Nope", t));
        Assert.Equal("Dark", t.Preset);
    }

    [Fact]
    public void Every_listed_preset_applies() =>
        Assert.All(ThemePresets.Names, name => Assert.True(ThemePresets.Apply(name, new ThemeSettings())));
}
