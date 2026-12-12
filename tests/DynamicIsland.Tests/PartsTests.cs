using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Views.Parts;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class PartsTests
{
    private static T Find<T>(FrameworkElement root, string name) where T : class => (T)root.FindName(name);

    [Fact]
    public void Compact_row_shows_a_string_label_as_text_and_collapses_empty_slots() => Sta.Run(() =>
    {
        var row = new CompactRow { Label = "Now playing" };
        var text = Find<TextBlock>(row, "LabelText");
        Assert.Equal("Now playing", text.Text);
        Assert.Equal(Visibility.Visible, text.Visibility);
        Assert.Equal(Visibility.Collapsed, Find<ContentPresenter>(row, "LabelPresenter").Visibility);
        Assert.Equal(Visibility.Collapsed, Find<ContentPresenter>(row, "LeadingPresenter").Visibility);
        Assert.Equal(Visibility.Collapsed, Find<ContentPresenter>(row, "TrailingPresenter").Visibility);

        var custom = new Border();
        row.Label = custom;
        row.Trailing = "3:21";
        Assert.Equal(Visibility.Collapsed, text.Visibility);
        Assert.Same(custom, Find<ContentPresenter>(row, "LabelPresenter").Content);
        Assert.Equal(Visibility.Visible, Find<ContentPresenter>(row, "TrailingPresenter").Visibility);
    });

    [Fact]
    public void Expanded_header_hides_an_empty_subtitle() => Sta.Run(() =>
    {
        var header = new ExpandedHeader { Title = "Song", Subtitle = "Artist", Badge = new Border() };
        var subtitle = Find<TextBlock>(header, "SubtitleText");
        Assert.Equal("Song", Find<TextBlock>(header, "TitleText").Text);
        Assert.Equal(Visibility.Visible, subtitle.Visibility);
        Assert.Equal(Visibility.Visible, Find<ContentPresenter>(header, "BadgePresenter").Visibility);

        header.Subtitle = "";
        Assert.Equal(Visibility.Collapsed, subtitle.Visibility);
    });

    [Fact]
    public void Expanded_header_collapses_an_empty_title() => Sta.Run(() =>
    {
        var header = new ExpandedHeader { Title = "Build finished", Subtitle = "All tests passed" };
        var title = Find<TextBlock>(header, "TitleText");
        Assert.Equal(Visibility.Visible, title.Visibility);

        header.Title = "";
        Assert.Equal(Visibility.Collapsed, title.Visibility);
        Assert.Equal(Visibility.Visible, Find<TextBlock>(header, "SubtitleText").Visibility);

        header.Title = "Back";
        Assert.Equal(Visibility.Visible, title.Visibility);
        Assert.Equal("Back", title.Text);
    });

    [Fact]
    public void Compact_row_shows_a_string_leading_as_a_centred_glyph() => Sta.Run(() =>
    {
        var accent = new SolidColorBrush(Colors.Orange);
        var row = new CompactRow { Leading = "", LeadingBrush = accent };
        var glyph = Find<TextBlock>(row, "LeadingText");
        Assert.Equal("", glyph.Text);
        Assert.Equal(Visibility.Visible, glyph.Visibility);
        Assert.Equal(16, glyph.FontSize);
        Assert.Equal(TextAlignment.Center, glyph.TextAlignment);
        Assert.Same(accent, glyph.Foreground);
        Assert.Equal(Visibility.Collapsed, Find<ContentPresenter>(row, "LeadingPresenter").Visibility);

        var art = new Border();
        row.Leading = art;
        Assert.Equal(Visibility.Collapsed, glyph.Visibility);
        Assert.Same(art, Find<ContentPresenter>(row, "LeadingPresenter").Content);
    });
}
