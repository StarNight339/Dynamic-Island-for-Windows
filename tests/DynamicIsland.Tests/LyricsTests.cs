using DynamicIsland.Core;
using Xunit;

namespace DynamicIsland.Tests;

public class LyricsTests
{
    private const string Lrc = """
        [ar:Someone]
        [ti:A Song]
        [00:12.50]First line
        [00:15.00]Second line
        [00:20.75][01:02.00]Chorus
        [00:30.00]
        """;

    [Fact]
    public void Parses_lines_in_time_order_and_skips_metadata()
    {
        var lyrics = Lyrics.ParseLrc(Lrc)!;
        Assert.Equal(["First line", "Second line", "Chorus", "", "Chorus"], lyrics.Lines.Select(l => l.Text));
        Assert.Equal(TimeSpan.FromSeconds(12.5), lyrics.Lines[0].At);
        Assert.Equal(TimeSpan.FromSeconds(62), lyrics.Lines[^1].At); // a line with two time tags appears twice
    }

    [Fact]
    public void Offset_tag_shifts_every_line() =>
        Assert.Equal(TimeSpan.FromSeconds(9.5), Lyrics.ParseLrc("[offset:+500]\n[00:10.00]x")!.Lines[0].At);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("just plain text\nno timings")]
    public void No_timed_lines_is_null(string? lrc) => Assert.Null(Lyrics.ParseLrc(lrc));

    [Theory]
    [InlineData(0, -1)]      // before the first line
    [InlineData(12.5, 0)]    // exactly on a line
    [InlineData(14.9, 0)]
    [InlineData(15, 1)]
    [InlineData(25, 2)]
    [InlineData(500, 4)]     // after the last line
    public void IndexAt_finds_the_line_being_sung(double seconds, int expected) =>
        Assert.Equal(expected, Lyrics.ParseLrc(Lrc)!.IndexAt(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData("Song (Official Video)", "Artist", "Song", "Artist")]
    [InlineData("Song [MV]", "Artist - Topic", "Song", "Artist")]
    [InlineData("Song (feat. Someone)", "Artist feat. Other", "Song", "Artist")]
    [InlineData("Song - Remastered 2011", "Artist", "Song", "Artist")]
    [InlineData("เพลง (Official MV)", "ศิลปิน", "เพลง", "ศิลปิน")]
    [InlineData("Song (Acoustic)", "Artist", "Song (Acoustic)", "Artist")] // a real version name stays
    public void Clean_drops_what_lyric_databases_do_not_have(string title, string artist, string cleanTitle, string cleanArtist) =>
        Assert.Equal((cleanTitle, cleanArtist), LyricsQuery.Clean(title, artist));

    [Fact]
    public void SplitDashed_splits_on_the_first_dash()
    {
        Assert.Equal(("Artist", "Song"), LyricsQuery.SplitDashed("Artist - Song"));
        Assert.Null(LyricsQuery.SplitDashed("No dash here"));
    }

    [Fact]
    public void Searches_try_both_dash_orders_then_free_text()
    {
        // A label channel uploads "Song (Alias) - Band"; the reported artist is the channel.
        var (title, artist) = LyricsQuery.Clean("Song (Alias) - Band feat. Guest [Official MV]", "Label Music");
        var urls = LyricsQuery.Searches(title, artist).ToList();
        Assert.Equal(
        [
            "api/search?track_name=Song%20%28Alias%29%20-%20Band&artist_name=Label%20Music",
            "api/search?track_name=Band&artist_name=Song%20%28Alias%29",
            "api/search?track_name=Song%20%28Alias%29&artist_name=Band",
            "api/search?q=Song%20Band",
        ], urls);
    }

    [Fact]
    public void Searches_without_a_dash_skip_the_split() =>
        Assert.Equal(2, LyricsQuery.Searches("Song", "Artist").Count()); // plain search + free text

    [Fact]
    public void PickBest_prefers_synced_with_the_closest_length()
    {
        LrclibTrack[] results =
        [
            new("Song", "Artist", 200, false, null),          // plain only
            new("Song", "Artist", 300, false, "[00:01.00]a"), // wrong version
            new("Song", "Artist", 211, false, "[00:01.00]b"),
            new("Song", "Artist", 210, true, "[00:01.00]c"),  // instrumental
        ];
        Assert.Equal("[00:01.00]b", LyricsQuery.PickBest(results, TimeSpan.FromSeconds(209))!.SyncedLyrics);
        Assert.Null(LyricsQuery.PickBest(results, TimeSpan.FromSeconds(100))); // nothing within 8 s
        Assert.Equal("[00:01.00]a", LyricsQuery.PickBest(results, TimeSpan.Zero)!.SyncedLyrics); // length unknown
    }
}
