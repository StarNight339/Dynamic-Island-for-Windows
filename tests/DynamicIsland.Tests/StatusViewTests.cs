using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Views;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class StatusViewTests
{
    private static readonly Color Ink = Color.FromRgb(0x1C, 0x1C, 0x1E); // the island's text on a light theme
    private static readonly Color Dim = Color.FromRgb(0x6E, 0x6E, 0x73);
    private static readonly Color Green = Color.FromRgb(0x30, 0xD1, 0x58);

    /// <summary>A view hosted like the island hosts it: the text colours come from the window's resources.</summary>
    private static StatusView Hosted()
    {
        var view = new StatusView();
        var host = new Border { Child = view };
        host.Resources["TextPrimary"] = new SolidColorBrush(Ink);
        host.Resources["TextSecondary"] = new SolidColorBrush(Dim);
        host.Resources["AccentGreen"] = new SolidColorBrush(Green);
        // Laid out so the trailing slot (bar and value) joins the tree, as it does on screen.
        host.Measure(new System.Windows.Size(400, 100));
        host.Arrange(new System.Windows.Rect(0, 0, 400, 100));
        return view;
    }

    private static Color ColourOf(Brush? brush) => Assert.IsType<SolidColorBrush>(brush).Color;

    [Fact]
    public void Neutral_status_uses_the_islands_text_colour() => Sta.Run(() =>
    {
        var view = Hosted();
        view.Set("", "Volume", 0.5, "50", null);
        Assert.Equal(Ink, ColourOf(view.CompactRoot.LeadingBrush));
        Assert.Equal(Ink, ColourOf(view.LevelBar.Foreground));
        Assert.Equal(Ink, ColourOf(view.ValueText.Foreground));
        Assert.Null(view.Accent); // neutral: no wash

        view.Set("", "Muted", 0, "", null, "TextSecondary");
        Assert.Equal(Dim, ColourOf(view.CompactRoot.LeadingBrush));
        Assert.Equal(Dim, ColourOf(view.ValueText.Foreground));
    });

    [Fact]
    public void State_colour_still_washes_and_neutral_follows_a_theme_change() => Sta.Run(() =>
    {
        var view = Hosted();
        view.Set("", "Charging", 0.8, "80%", new SolidColorBrush(Green));
        Assert.Equal(Green, ColourOf(view.LevelBar.Foreground));
        Assert.Equal(Green, view.Accent); // the battery still washes the island green

        view.Set("", "On battery", 0.8, "80%", null);
        Assert.Null(view.Accent);
        Assert.Equal(Ink, ColourOf(view.ValueText.Foreground));

        // The theme changes the window's text colour: a neutral status follows it.
        ((Border)view.Parent).Resources["TextPrimary"] = new SolidColorBrush(Colors.White);
        Assert.Equal(Colors.White, ColourOf(view.ValueText.Foreground));
        Assert.Equal(Colors.White, ColourOf(view.LevelBar.Foreground));
    });
}
