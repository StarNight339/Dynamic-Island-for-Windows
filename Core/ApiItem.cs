using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.Core;

/// <summary>How a progress item draws its value in the compact notch: a small bar (default) or a ring.</summary>
public enum ProgressStyle
{
    Bar,
    Ring,
}

/// <summary>A small icon: a Segoe Fluent glyph / emoji / short text, or a picture (when <see cref="Image"/> is set).</summary>
public sealed record ApiIcon(string? Glyph, NotifyImage? Image = null);

/// <summary>One figure of the large layout (slot 7): "490" "km" "3h left", with an optional icon.</summary>
public sealed record ApiStat(string Value, string? Unit = null, string? Label = null, ApiIcon? Icon = null);

/// <summary>
/// What an API item (a notification or a progress task) shows in the fixed template of <c>ApiItemView</c>.
/// Every field is optional: null means "not sent" (a progress update then keeps the previous value; the view shows the
/// slot empty or uses its default).
/// </summary>
public sealed record ApiItemContent
{
    /// <summary>Slot 2. One line; also what screen readers read when <see cref="TitleImage"/> replaces it.</summary>
    public string? Title { get; init; }

    /// <summary>Slot 3 (open layout only), up to two lines.</summary>
    public string? Body { get; init; }

    /// <summary>Slot 1: a Fluent glyph or emoji on an accent circle. <see cref="Image"/> beats it.</summary>
    public string? Icon { get; init; }

    /// <summary>The item's colour (badge, value, bar, countdown, notch tint). Null = <see cref="ApiItem.DefaultAccent"/>.</summary>
    public Brush? Accent { get; init; }

    /// <summary>Slot 1 as a picture (rounded square, cropped to fill).</summary>
    public NotifyImage? Image { get; init; }

    /// <summary>Slot 2 as a wordmark / logo (16 high compact, 22 open, up to 160 wide, never cropped).</summary>
    public NotifyImage? TitleImage { get; init; }

    /// <summary>Big picture (up to 440 × 160, never cropped). Opens the large layout.</summary>
    public NotifyImage? Hero { get; init; }

    /// <summary>Figures (slot 7), at most <see cref="ApiItem.MaxStats"/>. Any opens the large layout.</summary>
    public IReadOnlyList<ApiStat>? Stats { get; init; }

    /// <summary>Glyph or small picture next to the progress bar.</summary>
    public ApiIcon? BarIcon { get; init; }

    /// <summary>Null = not sent (bar).</summary>
    public ProgressStyle? ProgressStyle { get; init; }

    /// <summary>
    /// Priority item: shows the "Important" caption above the title. Null = not sent (a progress update keeps the
    /// previous value); false clears it.
    /// </summary>
    public bool? Important { get; init; }

    /// <summary>True when the item opens into the large (520 wide) layout.</summary>
    public bool IsLarge => Hero is not null || Stats is { Count: > 0 };

    /// <summary>This update laid over <paramref name="previous"/>: fields not sent keep their previous value.</summary>
    public ApiItemContent Over(ApiItemContent previous) => new()
    {
        Title = Title ?? previous.Title,
        Body = Body ?? previous.Body,
        Icon = Icon ?? previous.Icon,
        Accent = Accent ?? previous.Accent,
        Image = Image ?? previous.Image,
        TitleImage = TitleImage ?? previous.TitleImage,
        Hero = Hero ?? previous.Hero,
        Stats = Stats ?? previous.Stats,
        BarIcon = BarIcon ?? previous.BarIcon,
        ProgressStyle = ProgressStyle ?? previous.ProgressStyle,
        Important = Important ?? previous.Important,
    };
}

public static class ApiItem
{
    /// <summary>Figures beyond this are ignored.</summary>
    public const int MaxStats = 2;

    /// <summary>Resource key of the colour used when a sender gives none (Info blue).</summary>
    public const string DefaultAccentKey = "AccentInfo";

    public static readonly Color DefaultAccentColor = Color.FromRgb(0x0A, 0x84, 0xFF);

    private static readonly Brush FallbackAccent = Frozen(DefaultAccentColor);

    /// <summary>Info blue, following the theme when the app's resources are loaded. Call on the UI thread.</summary>
    public static Brush DefaultAccent =>
        Application.Current?.TryFindResource(DefaultAccentKey) as Brush ?? FallbackAccent;

    /// <summary>A brush from "#RRGGBB" / "#AARRGGBB" / a colour name, or null when missing or invalid.</summary>
    public static Brush? ParseAccent(string? value)
    {
        var none = Brushes.Transparent;
        var brush = Notifier.ParseBrush(value, none);
        return ReferenceEquals(brush, none) ? null : brush;
    }

    internal static SolidColorBrush Frozen(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }
}
