namespace DynamicIsland.Core.Settings;

/// <summary>A page in the settings window (and the source of quick-panel toggles).</summary>
public interface ISettingsSection
{
    string Title { get; }

    /// <summary>Segoe Fluent glyph for the sidebar.</summary>
    string Icon { get; }

    /// <summary>Creates fresh items each call; callers own them for as long as they are shown.</summary>
    IEnumerable<SettingItem> Build();
}

/// <summary>Section backed by one <see cref="ISettingsModel"/>; the helpers save and notify on every change.</summary>
public abstract class SettingsSection<T>(SettingsStore store) : ISettingsSection where T : class, ISettingsModel, new()
{
    protected SettingsStore Store => store;
    protected T Model => store.Get<T>();

    public abstract string Title { get; }
    public abstract string Icon { get; }
    public abstract IEnumerable<SettingItem> Build();

    /// <summary>Marks a fine-tuning row: shown only with "Show advanced" on.</summary>
    protected static TItem Advanced<TItem>(TItem item) where TItem : SettingItem
    {
        item.IsAdvanced = true;
        return item;
    }

    /// <summary>Puts a row in the card captioned <paramref name="group"/> on the settings page.</summary>
    protected static TItem Grouped<TItem>(string group, TItem item) where TItem : SettingItem
    {
        item.Group = group;
        return item;
    }

    /// <param name="primary">The section's main on/off switch, shown in its group header.</param>
    protected ToggleItem Toggle(string label, string? description, Func<T, bool> get, Action<T, bool> set,
        bool primary = false, string? icon = null) => new()
    {
        Label = label,
        Description = description,
        IsPrimary = primary,
        Icon = icon ?? Icon,
        Get = () => get(Model),
        Set = v => { set(Model, v); store.Save<T>(); },
    };

    protected NumberItem Number(string label, string? description, Func<T, int> get, Action<T, int> set,
        int min, int max, int step = 1, string unit = "", bool textBox = false) => new()
    {
        Label = label,
        Description = description,
        Get = () => get(Model),
        Set = v => { set(Model, v); store.Save<T>(); },
        Min = min,
        Max = max,
        Step = step,
        Unit = unit,
        UseTextBox = textBox,
    };

    protected ChoiceItem Choice(string label, string? description, IReadOnlyList<string> options, Func<T, string> get,
        Action<T, string> set, bool allowCustom = false, Func<string, string>? format = null) => new()
    {
        Label = label,
        Description = description,
        Options = options,
        AllowCustom = allowCustom,
        Format = format ?? (v => v),
        Get = () => get(Model),
        Set = v => { set(Model, v); store.Save<T>(); },
    };

    protected ColorItem Color(string label, string? description, Func<T, string> get, Action<T, string> set) => new()
    {
        Label = label,
        Description = description,
        Get = () => get(Model),
        Set = v => { set(Model, v); store.Save<T>(); },
    };

    protected NumberListItem NumberList(string label, string? description, Func<T, List<int>> get,
        int min, int max, Func<int, string> format) => new()
    {
        Label = label,
        Description = description,
        Get = () => get(Model),
        Saved = store.Save<T>,
        Min = min,
        Max = max,
        Format = format,
    };
}

/// <summary>
/// A sidebar page grouping related sections (e.g. Appearance = Theme + Motion). A page with one section shows its
/// rows directly; with several, each section is a group under its own header.
/// </summary>
/// <param name="Collapsible">Groups start folded to their header (and main switch), like the Activities page.</param>
public sealed record SettingsPage(string Title, string Icon, IReadOnlyList<ISettingsSection> Sections, bool Collapsible = false);

/// <summary>All settings pages, in sidebar order.</summary>
public sealed class SettingsRegistry(IReadOnlyList<SettingsPage> pages)
{
    public IReadOnlyList<SettingsPage> Pages => pages;
}
