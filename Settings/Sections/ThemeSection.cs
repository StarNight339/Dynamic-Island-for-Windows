using DynamicIsland.Core.Settings;

namespace DynamicIsland.Settings.Sections;

/// <summary>
/// The island's look. Every change applies live, on the island and in the notch preview on top of the page. Picking
/// a preset fills in the look; changing anything by hand afterwards turns the preset into "Custom". The essentials are
/// always shown; gradient, mesh, texture and the status colours are fine-tuning, under "Show advanced".
/// </summary>
public sealed class ThemeSection(SettingsStore store) : SettingsSection<ThemeSettings>(store)
{
    private static readonly string[] Fonts = ["", "Segoe UI Variable Text", "Segoe UI", "Leelawadee UI", "Bahnschrift", "Cascadia Code"];

    public override string Title => "Theme";
    public override string Icon => "";

    /// <summary>
    /// Presets in chip order: the four looks of the mockup (Black, Glass, Light glass, Graphite) first, then the
    /// other existing ones. Only the labels differ from the saved names, so settings.json keeps loading.
    /// </summary>
    internal static readonly string[] PresetChips =
    [
        "Dark", "Glass", "Glass Light", "Graphite",
        .. ThemePresets.Names.Except(["Dark", "Glass", "Glass Light", "Graphite"]),
        ThemePresets.Custom,
    ];

    internal static string PresetLabel(string preset) => preset switch
    {
        "Dark" => "Black",
        "Glass Light" => "Light glass",
        _ => preset,
    };

    public override IEnumerable<SettingItem> Build()
    {
        yield return new NotchPreviewItem { Label = "Preview", Get = () => Model };

        yield return Grouped("Theme", Choice("Preset", "A ready-made look. Size, corners and font are kept",
            PresetChips, m => m.Preset, (m, v) =>
            {
                if (v != ThemePresets.Custom) ThemePresets.Apply(v, m);
                else m.Preset = v;
            }, format: PresetLabel));
        yield return Grouped("Theme", Choice("Effect", "Glass is see-through frosted glass with a bright rim, like iOS; Gradient and Mesh blend colours",
            ThemeEffects.All, m => ThemeEffects.Normalize(m.Effect), Custom<string>((m, v) => m.Effect = v)));

        // The activity wash isn't part of a preset, so it doesn't turn it into "Custom".
        yield return Grouped("Colour", Toggle("Activity colours",
            "Wash the island in the colour of what's showing. Media uses the album art.",
            m => m.ActivityColours, (m, v) => m.ActivityColours = v));
        var strength = Grouped("Colour", Number("Colour strength", "How strong that wash is",
            m => (int)Math.Round(m.ColourStrength * 100), (m, v) => m.ColourStrength = v / 100.0, 0, 100, 5, "%"));
        strength.EnabledWhen = () => Model.ActivityColours;
        yield return strength;
        yield return Grouped("Colour", Color("Colour", "The island's colour (the tint for Glass, the base for Gradient and Mesh)",
            m => m.Background, Custom<string>((m, v) => m.Background = v)));
        yield return Grouped("Colour", Number("Opacity", "Lower lets more of the desktop show through", m => m.Opacity,
            Custom<int>((m, v) => m.Opacity = v), 30, 100, 5, "%"));
        yield return Grouped("Colour", Color("Accent", "Claude, progress bars, downloads. Adjusted on the island if it would be hard to read",
            m => m.Accent, Custom<string>((m, v) => m.Accent = v)));

        // Size, corners and font aren't part of a preset, so they don't turn it into "Custom".
        yield return Grouped("Size and font", Number("Size", "Scales the whole island", m => m.Scale,
            (m, v) => m.Scale = v, 80, 130, 5, "%"));
        yield return Grouped("Size and font", Number("Corner roundness", "Corner radius of the open island",
            m => m.CornerRadius, (m, v) => m.CornerRadius = v, 12, 48, 2));
        yield return Grouped("Size and font", Choice("Font", "Or type the name of any installed font and press Enter",
            Fonts, m => m.Font, (m, v) => m.Font = v, allowCustom: true, format: v => v.Length == 0 ? "Default" : v));

        // ---- fine-tuning, under "Show advanced" ----
        foreach (var item in FineTuning()) yield return Grouped("Fine-tuning", item);

        yield return Grouped("Reset", new ActionItem
        {
            Label = "Reset theme",
            Description = "Back to the original black island",
            ButtonText = "Reset",
            Run = () =>
            {
                var fresh = new ThemeSettings();
                var m = Model;
                foreach (var p in typeof(ThemeSettings).GetProperties().Where(p => p.CanWrite))
                    p.SetValue(m, p.GetValue(fresh));
                Store.Save<ThemeSettings>();
            },
        });
    }

    private IEnumerable<SettingItem> FineTuning()
    {
        yield return Advanced(Color("Gradient end colour", "Used by the Gradient effect", m => m.GradientTo,
            Custom<string>((m, v) => m.GradientTo = v)));
        yield return Advanced(Number("Gradient angle", "Used by the Gradient effect", m => m.GradientAngle,
            Custom<int>((m, v) => m.GradientAngle = v), 0, 360, 15, "°"));
        for (var i = 0; i < 4; i++)
        {
            var index = i;
            yield return Advanced(Color($"Mesh colour {index + 1}", index == 0 ? "The four colours blended by the Mesh effect" : null,
                m => index < m.MeshColors.Count ? m.MeshColors[index] : "#000000",
                Custom<string>((m, v) =>
                {
                    while (m.MeshColors.Count <= index) m.MeshColors.Add("#000000");
                    m.MeshColors[index] = v;
                })));
        }
        yield return Advanced(Toggle("Animated colours", "Slowly moves the Gradient and Mesh colours",
            m => m.AnimateColors, Custom<bool>((m, v) => m.AnimateColors = v)));
        yield return Advanced(Number("Animation speed", "Seconds per cycle (lower is faster)", m => m.AnimationSeconds,
            Custom<int>((m, v) => m.AnimationSeconds = v), 4, 60, 2, "s"));
        yield return Advanced(Toggle("Mossy texture", "A fine grain over the background", m => m.Texture,
            Custom<bool>((m, v) => m.Texture = v)));
        yield return Advanced(Number("Texture strength", null, m => m.TextureStrength,
            Custom<int>((m, v) => m.TextureStrength = v), 1, 10));
        yield return Advanced(Toggle("Use Windows accent colour", "Replaces the accent above", m => m.UseWindowsAccent,
            Custom<bool>((m, v) => m.UseWindowsAccent = v)));
        yield return Advanced(Color("Green", "Done, charging, copied", m => m.Green, Custom<string>((m, v) => m.Green = v)));
        yield return Advanced(Color("Orange", "Timer, warnings", m => m.Orange, Custom<string>((m, v) => m.Orange = v)));
        yield return Advanced(Color("Red", "Errors, low battery", m => m.Red, Custom<string>((m, v) => m.Red = v)));
    }

    /// <summary>Wraps a setter so a hand edit marks the preset as "Custom".</summary>
    private static Action<ThemeSettings, TValue> Custom<TValue>(Action<ThemeSettings, TValue> set) => (m, v) =>
    {
        set(m, v);
        m.Preset = ThemePresets.Custom;
    };
}
