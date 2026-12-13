using System.Globalization;
using System.Text.Json;

namespace DynamicIsland.Core;

/// <summary>A figure as sent: text only, pictures not loaded yet.</summary>
public sealed record ApiStatRequest(string Value, string? Unit, string? Label, string? Icon);

/// <summary>
/// The fields of a /notify or /progress request as sent, before any picture is loaded. Parsing is lenient: a field
/// of the wrong type counts as not sent, so a bad payload never fails the request.
/// </summary>
public sealed record ApiItemRequest
{
    public const string DefaultNotifyTitle = "Notification";
    public const string DefaultNotifyIcon = "\uEA8F"; // bell
    public const double DefaultNotifySeconds = 5;

    public string? Title { get; init; }
    public string? Body { get; init; }
    public string? Icon { get; init; }
    public string? Color { get; init; }
    public string? Image { get; init; }
    public string? TitleImage { get; init; }
    public string? Hero { get; init; }

    /// <summary>Null when "stats" wasn't an array; otherwise at most <see cref="ApiItem.MaxStats"/> figures.</summary>
    public IReadOnlyList<ApiStatRequest>? Stats { get; init; }

    public string? BarIcon { get; init; }
    public ProgressStyle? ProgressStyle { get; init; }

    /// <summary>Null when neither "important" nor "priority" was sent (see <see cref="IsImportant"/>).</summary>
    public bool? Important { get; init; }

    /// <summary>/notify: seconds on screen. /progress: unused.</summary>
    public double? Duration { get; init; }

    /// <summary>/progress: 0..100.</summary>
    public double? Progress { get; init; }

    /// <summary>/progress: the task's id ("default" when missing).</summary>
    public string Id { get; init; } = "default";

    /// <summary>/progress: remove the task.</summary>
    public bool Dismiss { get; init; }

    /// <summary>All fields as sent; nothing filled in.</summary>
    public static ApiItemRequest Parse(JsonElement json) => new()
    {
        Title = ApiJson.Str(json, "title"),
        Body = ApiJson.Str(json, "body") ?? ApiJson.Str(json, "message"),
        Icon = ApiJson.Str(json, "icon"),
        Color = ApiJson.Str(json, "color"),
        Image = ApiJson.Str(json, "image"),
        TitleImage = ApiJson.Str(json, "titleImage"),
        Hero = ApiJson.Str(json, "hero"),
        Stats = ParseStats(json),
        BarIcon = ApiJson.Str(json, "barIcon"),
        ProgressStyle = ParseProgressStyle(json),
        Important = IsImportant(json),
        Duration = ApiJson.Num(json, "duration"),
        Progress = ApiJson.Num(json, "progress"),
        Id = ApiJson.Str(json, "id") ?? "default",
        Dismiss = ApiJson.Bool(json, "dismiss"),
    };

    /// <summary>A /notify request, with the defaults a notification has always had (title, bell icon, 5 s).</summary>
    public static ApiItemRequest ParseNotify(JsonElement json)
    {
        var r = Parse(json);
        return r with
        {
            Title = r.Title ?? DefaultNotifyTitle,
            Icon = r.Icon ?? DefaultNotifyIcon,
            Duration = r.Duration ?? DefaultNotifySeconds,
        };
    }

    /// <summary>
    /// True for "priority": "high" / "urgent" / "critical" (or a number ≥ 2), or "important": true. False when either
    /// was sent but says otherwise ("important": false, "priority": "normal" or a number below 2), so a progress
    /// update can clear it. Null when neither was sent (or not as a boolean / string / number): keep what was there.
    /// </summary>
    public static bool? IsImportant(JsonElement json)
    {
        bool? important = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("important", out var flag)
                          && flag.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? flag.ValueKind == JsonValueKind.True
            : null;
        bool? priority = ApiJson.Num(json, "priority") is { } level ? level >= 2
            : ApiJson.Str(json, "priority") is { } name ? name.Trim().ToLowerInvariant() is "high" or "urgent" or "critical"
            : null;
        return important == true || priority == true ? true : important ?? priority;
    }

    /// <summary>"ring" → ring; any other string → bar; not a string → not sent.</summary>
    private static ProgressStyle? ParseProgressStyle(JsonElement json) =>
        ApiJson.Str(json, "progressStyle") is { } s
            ? s.Trim().Equals("ring", StringComparison.OrdinalIgnoreCase) ? Core.ProgressStyle.Ring : Core.ProgressStyle.Bar
            : null;

    /// <summary>The first <see cref="ApiItem.MaxStats"/> objects with a value; anything else in the array is skipped.</summary>
    private static IReadOnlyList<ApiStatRequest>? ParseStats(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("stats", out var array)
            || array.ValueKind != JsonValueKind.Array)
            return null;

        var stats = new List<ApiStatRequest>();
        foreach (var item in array.EnumerateArray())
        {
            if (stats.Count == ApiItem.MaxStats) break;
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("value", out var v)) continue;
            var value = v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetDouble().ToString(CultureInfo.InvariantCulture),
                _ => null,
            };
            if (string.IsNullOrWhiteSpace(value)) continue;
            stats.Add(new ApiStatRequest(value, ApiJson.Str(item, "unit"), ApiJson.Str(item, "label"), ApiJson.Str(item, "icon")));
        }
        return stats;
    }

    /// <summary>
    /// Loads the pictures (off the UI thread; results are frozen) and builds the content. <paramref name="color"/> that
    /// is missing or invalid leaves <see cref="ApiItemContent.Accent"/> null.
    /// </summary>
    public async Task<ApiItemContent> LoadAsync()
    {
        var image = ImageLoader.LoadAsync(Image);
        var titleImage = ImageLoader.LoadAsync(TitleImage, ImageLoader.WordmarkDecodeSize);
        var hero = ImageLoader.LoadAsync(Hero, ImageLoader.HeroDecodeSize);
        var barIcon = LoadIconAsync(BarIcon);
        var statIcons = (Stats ?? []).Select(s => LoadIconAsync(s.Icon)).ToArray();
        await Task.WhenAll([image, titleImage, hero, barIcon, .. statIcons]);

        return new ApiItemContent
        {
            Title = Title,
            Body = Body,
            Icon = Icon,
            Accent = ApiItem.ParseAccent(Color),
            Image = image.Result,
            TitleImage = titleImage.Result,
            Hero = hero.Result,
            Stats = Stats?.Select((s, i) => new ApiStat(s.Value, s.Unit, s.Label, statIcons[i].Result)).ToList(),
            BarIcon = barIcon.Result,
            ProgressStyle = ProgressStyle,
            Important = Important,
        };
    }

    /// <summary>A glyph / emoji stays text; a URL, path or data URI is loaded (null if that fails).</summary>
    private static async Task<ApiIcon?> LoadIconAsync(string? source)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        if (!LooksLikeImageSource(source)) return new ApiIcon(source.Trim());
        var image = await ImageLoader.LoadAsync(source);
        return image is null ? null : new ApiIcon(null, image);
    }

    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico", ".webp"];

    /// <summary>
    /// True for a data: URI, an http(s) or file URL, a full path (drive or UNC) or a name ending in a picture
    /// extension; false for anything else, which is shown as text: a glyph, an emoji, or text such as "v1.2" or "1/2".
    /// </summary>
    public static bool LooksLikeImageSource(string source)
    {
        var s = source.Trim();
        if (s.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return true;
        if (Uri.TryCreate(s, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "file") return true;
        if (System.IO.Path.IsPathFullyQualified(s)) return true;
        return ImageExtensions.Any(ext => s.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Lenient JSON field readers: a missing field or one of the wrong type reads as null / false.</summary>
internal static class ApiJson
{
    public static bool Bool(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    public static string? Str(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    public static double? Num(JsonElement json, string name)
    {
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
        return v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), out var d) ? d : null;
    }
}
