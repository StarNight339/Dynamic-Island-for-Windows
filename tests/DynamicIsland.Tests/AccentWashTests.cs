using System.Windows.Media;
using DynamicIsland.Core;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class AccentWashTests
{
    private static Color C(string hex) => ThemeManager.ParseColor(hex, Colors.Magenta);

    [Fact]
    public void Wash_matches_the_mockup_at_the_default_strength()
    {
        // Main.dc.html: compact surface = mix(black, accent, 0.16), open = mix(black, accent, 0.24).
        const double strength = 0.4;
        var timer = C("#FF9F0A");
        Assert.Equal(ThemeManager.Mix(Colors.Black, timer, 0.16),
            ThemeManager.Washed(Colors.Black, timer, strength * ThemeManager.WashCompact));
        Assert.Equal(ThemeManager.Mix(Colors.Black, timer, 0.24),
            ThemeManager.Washed(Colors.Black, timer, strength * ThemeManager.WashOpen));
    }

    [Theory]
    [InlineData("#FF9F0A", "#000000")]  // timer on black
    [InlineData("#FFD60A", "#F2F2F5")]  // shelf yellow on light glass
    [InlineData("#34C759", "#F2F2F5")]  // done green on light glass
    [InlineData("#40C8E0", "#FFFFFF")]
    [InlineData("#0A84FF", "#1C1C1E")]
    [InlineData("#FFD60A", "#000000")]
    public void Island_accents_stay_three_to_one_on_their_own_wash(string accent, string surface)
    {
        for (var strength = 0.0; strength <= 1.0; strength += 0.1)
        {
            var a = C(accent);
            var s = C(surface);
            var drawn = ThemeManager.IslandAccent(a, s, activityColours: true, strength);
            var washed = ThemeManager.Washed(s, a, strength * ThemeManager.WashOpen);
            Assert.True(ThemeManager.Contrast(drawn, washed) >= 3 - 0.01,
                $"{accent} on {surface} at {strength:0.0}: {ThemeManager.Contrast(drawn, washed):0.00}:1");
        }
    }

    [Fact]
    public void Without_activity_colours_accents_are_checked_on_the_plain_surface()
    {
        var accent = C("#FF9F0A");
        Assert.Equal(ThemeManager.EnsureContrast(accent, Colors.White),
            ThemeManager.IslandAccent(accent, Colors.White, activityColours: false, strength: 1));
    }

    [Fact]
    public void Text_brushes_follow_the_ink()
    {
        var dark = ThemeManager.TextBrushes(darkText: true).ToDictionary(p => p.Key, p => p.Brush);
        var light = ThemeManager.TextBrushes(darkText: false).ToDictionary(p => p.Key, p => p.Brush);
        Assert.Equal(Colors.White, ((SolidColorBrush)light["TextPrimary"]).Color);
        Assert.True(ThemeManager.Luminance(((SolidColorBrush)dark["TextPrimary"]).Color) < 0.05);
        Assert.Equal(light.Keys.Order(), dark.Keys.Order());
        Assert.Contains("TextSecondary", dark.Keys);
        Assert.All(dark.Values, b => Assert.True(b.IsFrozen));
    }
}
