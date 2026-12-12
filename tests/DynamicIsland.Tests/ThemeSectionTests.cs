using System.IO;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Core;
using DynamicIsland.Core.Settings;
using DynamicIsland.Settings.Sections;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class ThemeSectionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DynamicIslandTests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Activity_colours_toggle_reads_and_writes_the_theme() => Sta.Run(() =>
    {
        var store = new SettingsStore(FilePath);
        var items = new ThemeSection(store).Build().ToList();
        var toggle = Assert.IsType<ToggleItem>(Assert.Single(items, i => i.Label == "Activity colours"));
        Assert.Equal("Wash the island in the colour of what's showing. Media uses the album art.", toggle.Description);
        Assert.Equal("Colour", toggle.Group);

        Assert.True(toggle.Value);
        string? saved = null;
        store.Changed += id => saved = id;
        toggle.Value = false;
        Assert.False(store.Get<ThemeSettings>().ActivityColours);
        Assert.Equal(ThemeSettings.SectionId, saved);
        // Not part of a preset: the chosen preset stays.
        Assert.Equal("Dark", store.Get<ThemeSettings>().Preset);

        store.Flush();
        Assert.False(new SettingsStore(FilePath).Get<ThemeSettings>().ActivityColours);
    });

    [Fact]
    public void Colour_strength_slider_maps_percent_onto_the_theme_and_follows_the_toggle() => Sta.Run(() =>
    {
        var store = new SettingsStore(FilePath);
        var items = new ThemeSection(store).Build().ToList();
        var strength = Assert.IsType<NumberItem>(Assert.Single(items, i => i.Label == "Colour strength"));
        Assert.Equal((0, 100, "%"), (strength.Min, strength.Max, strength.Unit));
        Assert.Equal(40, strength.Value); // the default 0.4

        strength.Value = 70;
        Assert.Equal(0.7, store.Get<ThemeSettings>().ColourStrength, 6);
        strength.Value = 150; // clamped by the slider's range
        Assert.Equal(1.0, store.Get<ThemeSettings>().ColourStrength, 6);
        Assert.Equal("Dark", store.Get<ThemeSettings>().Preset);

        Assert.True(strength.IsEnabled);
        store.Get<ThemeSettings>().ActivityColours = false;
        Assert.False(strength.IsEnabled);
    });

    [Fact]
    public void Preset_chips_keep_every_preset_and_relabel_the_mockup_ones() => Sta.Run(() =>
    {
        var store = new SettingsStore(FilePath);
        var preset = Assert.IsType<ChoiceItem>(Assert.Single(new ThemeSection(store).Build(), i => i.Label == "Preset"));
        Assert.Equal(["Dark", "Glass", "Glass Light", "Graphite"], preset.Options.Take(4));
        Assert.Equal(ThemePresets.Names.Order(), preset.Options.Where(o => o != ThemePresets.Custom).Order());
        Assert.Equal(ThemePresets.Custom, preset.Options[^1]);
        Assert.Equal(["Black", "Glass", "Light glass", "Graphite", "Custom"],
            new[] { "Dark", "Glass", "Glass Light", "Graphite", "Custom" }.Select(preset.Format));

        preset.Set("Glass Light"); // saved under its old name, so settings.json stays compatible
        Assert.Equal("Glass Light", store.Get<ThemeSettings>().Preset);
    });

    [Fact]
    public void Page_starts_with_the_preview_and_groups_the_rows() => Sta.Run(() =>
    {
        var items = new ThemeSection(new SettingsStore(FilePath)).Build().ToList();
        Assert.IsType<NotchPreviewItem>(items[0]);
        Assert.True(items[0].Standalone);
        Assert.All(items.Skip(1), i => Assert.False(string.IsNullOrEmpty(i.Group)));
        Assert.All(items.Where(i => i.IsAdvanced), i => Assert.Equal("Fine-tuning", i.Group));
    });

    [Fact]
    public void Preview_washes_the_notch_only_with_activity_colours_on() => Sta.Run(() =>
    {
        var theme = new ThemeSettings { ColourStrength = 0.4 };
        Assert.Equal(0.4 * NotchPreviewItem.CompactWash, NotchPreviewItem.Describe(theme).Wash, 6);
        Assert.False(NotchPreviewItem.Describe(theme).DarkText);

        theme.ActivityColours = false;
        Assert.Equal(0, NotchPreviewItem.Describe(theme).Wash);

        ThemePresets.Apply("Glass Light", theme);
        Assert.True(NotchPreviewItem.Describe(theme).DarkText);
    });

    [Fact]
    public void Preview_text_follows_the_islands_open_wash_rule() => Sta.Run(() =>
    {
        // A mid grey where the compact wash (0.4) still reads white but the open wash (0.6), which the island uses
        // for both layouts, flips to dark text.
        var grey = Color.FromRgb(0x5F, 0x5F, 0x5F);
        var theme = new ThemeSettings { Effect = ThemeEffects.Solid, Background = "#5F5F5F", Opacity = 100, ColourStrength = 1 };
        var accent = NotchPreviewItem.SampleAccent;
        Assert.False(ThemeManager.PrefersDarkText(ThemeManager.Washed(grey, accent, ThemeManager.WashCompact)));
        Assert.True(ThemeManager.PrefersDarkText(ThemeManager.Washed(grey, accent, ThemeManager.WashOpen)));

        Assert.True(NotchPreviewItem.Describe(theme).DarkText);
        Assert.Equal(ThemeManager.WashedPrefersDarkText(grey, accent, 1), NotchPreviewItem.Describe(theme).DarkText);

        theme.ActivityColours = false; // no wash: the plain surface decides, as on the island
        Assert.Equal(ThemeManager.PrefersDarkText(grey), NotchPreviewItem.Describe(theme).DarkText);
    });

    [Fact]
    public void Preview_editor_builds_and_follows_refresh() => Sta.Run(() =>
    {
        var theme = new ThemeSettings();
        var item = new NotchPreviewItem { Label = "Preview", Get = () => theme };
        var editor = item.CreateEditor();
        Assert.IsAssignableFrom<FrameworkElement>(editor);
        theme.ActivityColours = false;
        item.Refresh(); // re-renders without throwing
    });
}
