using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DynamicIsland.Core;

/// <summary>One line of time-synced lyrics.</summary>
public sealed record LyricLine(TimeSpan At, string Text);

/// <summary>Time-synced lyrics for a track, with a lookup for the line playing at a given moment.</summary>
public sealed class Lyrics(IReadOnlyList<LyricLine> lines)
{
    public IReadOnlyList<LyricLine> Lines => lines;

    /// <summary>Index of the line being sung at <paramref name="position"/>, or -1 before the first line.</summary>
    public int IndexAt(TimeSpan position)
    {
        // Binary search for the last line that has started.
        int lo = 0, hi = lines.Count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (lines[mid].At <= position)
            {
                found = mid;
                lo = mid + 1;
            }
            else hi = mid - 1;
        }
        return found;
    }

    /// <summary>
    /// Parses LRC ("[mm:ss.xx] text", several time tags per line allowed, metadata tags ignored). Returns null when
    /// there are no timed lines.
    /// </summary>
    public static Lyrics? ParseLrc(string? lrc)
    {
        if (string.IsNullOrWhiteSpace(lrc)) return null;
        var offset = TimeSpan.Zero;
        var result = new List<LyricLine>();
        foreach (var raw in lrc.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (OffsetTag.Match(line) is { Success: true } o && int.TryParse(o.Groups[1].Value, out var ms))
            {
                offset = TimeSpan.FromMilliseconds(ms); // positive = lyrics come earlier
                continue;
            }
            var tags = TimeTag.Matches(line);
            if (tags.Count == 0) continue;
            var text = line[(tags[^1].Index + tags[^1].Length)..].Trim();
            foreach (Match tag in tags)
            {
                var minutes = int.Parse(tag.Groups[1].Value, CultureInfo.InvariantCulture);
                var seconds = double.Parse(tag.Groups[2].Value, CultureInfo.InvariantCulture);
                var at = TimeSpan.FromSeconds(minutes * 60 + seconds) - offset;
                result.Add(new LyricLine(at < TimeSpan.Zero ? TimeSpan.Zero : at, text));
            }
        }
        if (result.Count == 0) return null;
        result.Sort((a, b) => a.At.CompareTo(b.At));
        return new Lyrics(result);
    }

    private static readonly Regex TimeTag = new(@"\[(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)\]", RegexOptions.Compiled);
    private static readonly Regex OffsetTag = new(@"^\[offset:\s*([+-]?\d+)\]", RegexOptions.Compiled | RegexOptions.IgnoreCase);
}

/// <summary>
/// Finds synced lyrics on LRCLIB (lrclib.net: free, no account). Only the song title, artist and length are sent.
/// Results are cached on disk, so a song is looked up once; "not found" is remembered for the session.
/// </summary>
public sealed class LyricsClient
{
    private static readonly HttpClient Http = CreateHttp();
    private readonly string _cacheDir;
    private readonly HashSet<string> _missing = [];

    public LyricsClient(string cacheDir) => _cacheDir = cacheDir;

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8), BaseAddress = new Uri("https://lrclib.net/") };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("DynamicIsland/" + Updater.Current.ToString(3)); // LRCLIB asks for one
        return http;
    }

    public async Task<Lyrics?> GetAsync(string title, string artist, TimeSpan duration, CancellationToken ct)
    {
        var (cleanTitle, cleanArtist) = LyricsQuery.Clean(title, artist);
        if (cleanTitle.Length == 0) return null;
        var key = CacheKey(cleanTitle, cleanArtist);
        if (_missing.Contains(key)) return null;

        var file = Path.Combine(_cacheDir, key + ".lrc");
        try
        {
            if (File.Exists(file)) return Lyrics.ParseLrc(await File.ReadAllTextAsync(file, ct));
        }
        catch (IOException) { }

        string? lrc = null;
        foreach (var query in LyricsQuery.Searches(cleanTitle, cleanArtist))
        {
            lrc = await SearchAsync(query, duration, ct);
            if (lrc is not null) break;
        }

        var lyrics = Lyrics.ParseLrc(lrc);
        if (lyrics is null)
        {
            _missing.Add(key);
            return null;
        }
        try
        {
            Directory.CreateDirectory(_cacheDir);
            await File.WriteAllTextAsync(file, lrc, ct);
        }
        catch (IOException) { }
        return lyrics;
    }

    private static async Task<string?> SearchAsync(string query, TimeSpan duration, CancellationToken ct)
    {
        try
        {
            using var response = await Http.GetAsync(query, ct);
            if (!response.IsSuccessStatusCode) return null;
            var results = await response.Content.ReadFromJsonArrayAsync(ct);
            return LyricsQuery.PickBest(results, duration)?.SyncedLyrics;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return null; // offline or LRCLIB is down: just no lyrics
        }
    }

    private static string CacheKey(string title, string artist) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{title}\n{artist}".ToLowerInvariant())))[..16];
}

/// <summary>One LRCLIB search result.</summary>
public sealed record LrclibTrack(
    [property: JsonPropertyName("trackName")] string? TrackName,
    [property: JsonPropertyName("artistName")] string? ArtistName,
    [property: JsonPropertyName("duration")] double? Duration,
    [property: JsonPropertyName("instrumental")] bool Instrumental,
    [property: JsonPropertyName("syncedLyrics")] string? SyncedLyrics);

/// <summary>Turns what media players report into a lyrics search, and picks the best result (pure, unit-tested).</summary>
public static class LyricsQuery
{
    /// <summary>
    /// Drops what lyric databases don't have: "(Official Video)", "[MV]", "(Lyrics)", "- Remastered 2011", " - Topic"
    /// channel suffixes and "feat." credits.
    /// </summary>
    public static (string Title, string Artist) Clean(string? title, string? artist)
    {
        var t = (title ?? "").Trim();
        t = Noise.Replace(t, "");
        t = Remaster.Replace(t, "");
        t = Feat.Replace(t, "");
        t = Spaces.Replace(t, " ").Trim(' ', '-', '|', '·');

        var a = (artist ?? "").Trim();
        if (a.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase)) a = a[..^8];
        a = Feat.Replace(a, "");
        a = Spaces.Replace(a, " ").Trim();
        return (t, a);
    }

    /// <summary>"A - B" → (A, B); null when the title has no dash.</summary>
    public static (string Left, string Right)? SplitDashed(string title)
    {
        var i = title.IndexOf(" - ", StringComparison.Ordinal);
        if (i <= 0 || i >= title.Length - 3) return null;
        return (title[..i].Trim(), title[(i + 3)..].Trim());
    }

    /// <summary>
    /// LRCLIB search URLs to try in order, for a cleaned title and artist. Video uploads often put both in the title
    /// ("Artist - Song" or "Song - Artist") while the "artist" is a channel or label, so after the plain search both
    /// dash orders are tried, then a free-text search without "(alias)" parentheses.
    /// </summary>
    public static IEnumerable<string> Searches(string title, string artist)
    {
        static string Track(string track, string artist) => "api/search?track_name=" + Uri.EscapeDataString(track)
            + (artist.Length > 0 ? "&artist_name=" + Uri.EscapeDataString(artist) : "");

        var seen = new HashSet<string>();
        IEnumerable<string> All()
        {
            yield return Track(title, artist);
            if (SplitDashed(title) is { } split)
            {
                yield return Track(split.Right, split.Left); // Artist - Song
                yield return Track(split.Left, split.Right); // Song - Artist
            }
            var words = Spaces.Replace(Parenthetical.Replace(title.Replace(" - ", " "), " "), " ").Trim();
            if (words.Length > 0) yield return "api/search?q=" + Uri.EscapeDataString(words);
        }
        foreach (var url in All())
            if (seen.Add(url)) yield return url;
    }

    private static readonly Regex Parenthetical = new(@"\s*[\(\[][^\)\]]*[\)\]]", RegexOptions.Compiled);

    /// <summary>The synced result whose length is closest to the track's (within 8 s when the length is known).</summary>
    public static LrclibTrack? PickBest(IEnumerable<LrclibTrack> results, TimeSpan duration)
    {
        var synced = results.Where(r => !r.Instrumental && !string.IsNullOrWhiteSpace(r.SyncedLyrics)).ToList();
        if (synced.Count == 0) return null;
        if (duration <= TimeSpan.Zero) return synced[0];
        var best = synced.MinBy(r => Math.Abs((r.Duration ?? double.MaxValue) - duration.TotalSeconds))!;
        return best.Duration is { } d && Math.Abs(d - duration.TotalSeconds) <= 8 ? best : null;
    }

    private static readonly Regex Noise = new(
        @"\s*[\(\[【](?:[^\)\]】]*?\b(?:official|video|audio|lyrics?|lyric video|mv|m/v|hd|hq|4k|visualizer|live|color coded)\b[^\)\]】]*)[\)\]】]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Remaster = new(@"\s+-\s+(?:\d{4}\s+)?remaster(?:ed)?(?:\s+\d{4})?.*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Feat = new(@"\s*[\(\[]?\s*\b(?:feat\.?|ft\.?|featuring)\s+[^\)\]]*[\)\]]?",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Spaces = new(@"\s{2,}", RegexOptions.Compiled);
}

internal static class LrclibJson
{
    public static async Task<List<LrclibTrack>> ReadFromJsonArrayAsync(this HttpContent content, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct);
        return await JsonSerializer.DeserializeAsync<List<LrclibTrack>>(stream, cancellationToken: ct) ?? [];
    }
}
