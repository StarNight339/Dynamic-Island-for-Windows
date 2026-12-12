using System.Windows;
using System.Windows.Media;
using DynamicIsland.Views;

namespace DynamicIsland.Core;

/// <summary>Shows a transient, auto-expanding notification. A newer one replaces the older.</summary>
public sealed class Notifier(ActivityManager activities)
{
    /// <summary>
    /// Shows <paramref name="content"/> in the API template for <paramref name="seconds"/> (1–60), with a countdown line.
    /// A missing title, icon or colour shows as "Notification", the bell and Info blue. <see cref="ApiItemContent.Important"/>
    /// breaks through a hidden island and adds the "Important" caption.
    /// </summary>
    public void Show(ApiItemContent content, double seconds = ApiItemRequest.DefaultNotifySeconds)
    {
        var view = new ApiItemView();
        view.SetContent(content with
        {
            Title = content.Title ?? ApiItemRequest.DefaultNotifyTitle,
            Icon = content.Icon ?? ApiItemRequest.DefaultNotifyIcon,
            Accent = content.Accent ?? ApiItem.DefaultAccent,
        });
        var duration = TimeSpan.FromSeconds(Math.Clamp(double.IsNaN(seconds) ? 5 : seconds, 1, 60));
        view.StartCountdown(duration);
        activities.Post(new Activity
        {
            Id = "notify",
            View = view,
            Priority = Priority.Notification,
            AutoExpand = true,
            Important = content.Important == true,
        }, duration);
    }

    /// <summary>Shorthand for the app's own notifications.</summary>
    /// <param name="icon">A Segoe Fluent Icons glyph (private-use char) or any text/emoji, shown in colour.</param>
    public void Show(string title, string? body, string icon, Brush accent, double seconds = 5, NotifyImage? image = null,
        bool important = false) =>
        Show(new ApiItemContent { Title = title, Body = body, Icon = icon, Accent = accent, Image = image, Important = important },
            seconds);

    public static Brush Brush(string resourceKey) => (Brush)Application.Current.FindResource(resourceKey);

    /// <summary>Parses "#RRGGBB" / "#AARRGGBB" / named colors, falling back to <paramref name="fallback"/>.</summary>
    public static Brush ParseBrush(string? value, Brush fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        try
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            b.Freeze();
            return b;
        }
        catch (FormatException)
        {
            return fallback;
        }
    }
}
