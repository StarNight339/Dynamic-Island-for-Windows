using System.Windows;
using System.Windows.Media;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class TokensTests
{
    private static ResourceDictionary LoadTokens() =>
        (ResourceDictionary)Application.LoadComponent(new Uri("/DynamicIsland;component/Themes/Tokens.xaml", UriKind.Relative));

    [Fact]
    public void Tokens_load_with_the_keys_the_app_uses() => Sta.Run(() =>
    {
        var tokens = LoadTokens();
        // Looked up by views, providers and ThemeManager; they used to live in App.xaml.
        foreach (var key in new[] { "AccentGreen", "AccentOrange", "AccentRed", "AccentClaude" })
            Assert.IsType<SolidColorBrush>(tokens[key]);
        Assert.Equal(Color.FromRgb(0xD9, 0x77, 0x57), ((SolidColorBrush)tokens["AccentClaude"]).Color);
        Assert.Equal(13.0, tokens["FontBody"]);
        Assert.Equal(new CornerRadius(28), tokens["RadiusIsland"]);
        Assert.Equal(new Thickness(8, 0, 14, 0), tokens["PadCompact"]);
        Assert.IsType<Style>(tokens["Text.BodyStrong"]);
    });
}
