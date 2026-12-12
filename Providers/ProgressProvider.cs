using DynamicIsland.Core;
using DynamicIsland.Views;

namespace DynamicIsland.Providers;

/// <summary>
/// Progress bars pushed over the API, one activity per id. Each update edits the same view in place;
/// at 100% it turns green and lingers briefly. An important task breaks through a hidden island and opens straight
/// away, like an important notification. A sender that goes quiet is cleaned up by <see cref="StaleAfter"/>.
/// </summary>
public sealed class ProgressProvider(ActivityManager activities)
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan LingerWhenDone = TimeSpan.FromSeconds(3);

    /// <summary>What a new task shows until the sender says otherwise.</summary>
    internal static readonly ApiItemContent Defaults = new() { Title = "Progress", Icon = "\uE896" }; // Download glyph

    private sealed class Entry(Activity activity, ApiItemView view)
    {
        /// <summary>Replaced (same id and view) when the task turns important or back, so the island re-evaluates it.</summary>
        public Activity Activity { get; set; } = activity;
        public ApiItemView View { get; } = view;
        public ApiItemContent Content = Defaults;
        public double Fraction;
    }

    private readonly Dictionary<string, Entry> _tasks = new();

    /// <summary>
    /// Creates or updates the task <paramref name="id"/>. Fields of <paramref name="update"/> that are null keep their
    /// previous value; a missing colour is Info blue.
    /// </summary>
    /// <param name="percent">0..100; null keeps the previous value.</param>
    public void Update(string id, ApiItemContent update, double? percent)
    {
        var t = GetOrCreate("progress:" + id);
        t.Content = update.Over(t.Content);
        if (percent is { } p && !double.IsNaN(p)) t.Fraction = Math.Clamp(p / 100, 0, 1);

        // Like an important notification: breaks through a hidden island and opens straight away. "important": false /
        // "priority": "normal" drops it again; leaving it out keeps it (see ApiItemContent.Over).
        var important = t.Content.Important == true;
        if (t.Activity.Important != important) t.Activity = NewActivity(t.Activity.Id, t.View, important);

        t.View.SetContent(t.Content with { Accent = t.Content.Accent ?? ApiItem.DefaultAccent });
        if (t.Fraction >= 1)
        {
            t.View.SetDone();
            activities.Post(t.Activity, LingerWhenDone);
        }
        else
        {
            t.View.ClearDone();
            t.View.SetProgress(t.Fraction);
            activities.Post(t.Activity, StaleAfter);
        }
    }

    /// <summary>Shorthand for the app's own progress (updates). Null arguments keep the previous value.</summary>
    /// <param name="percent">0..100</param>
    public void Update(string id, string? title, string? body, string? icon, string? color, NotifyImage? image, double? percent) =>
        Update(id, new ApiItemContent { Title = title, Body = body, Icon = icon, Accent = ApiItem.ParseAccent(color), Image = image },
            percent);

    public void Dismiss(string id)
    {
        var key = "progress:" + id;
        activities.Remove(key);
        _tasks.Remove(key);
    }

    private Entry GetOrCreate(string key)
    {
        // An entry whose activity already expired starts over fresh rather than inheriting old fields.
        if (_tasks.TryGetValue(key, out var t) && activities.Contains(key)) return t;

        // Entries whose activity expired (finished, or the sender went quiet) are never looked up again unless the
        // same id comes back; drop them here so senders using a fresh id per task don't grow this forever.
        foreach (var stale in _tasks.Keys.Where(k => !activities.Contains(k)).ToList()) _tasks.Remove(stale);
        var view = new ApiItemView();
        t = new Entry(NewActivity(key, view, important: false), view);
        _tasks[key] = t;
        return t;
    }

    private static Activity NewActivity(string key, ApiItemView view, bool important) =>
        new() { Id = key, View = view, Priority = Priority.Progress, Important = important, AutoExpand = important };
}
