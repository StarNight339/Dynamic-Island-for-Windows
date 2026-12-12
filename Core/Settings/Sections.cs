namespace DynamicIsland.Core.Settings;

// Defaults match the app's behaviour before settings existed.

public sealed class GeneralSettings : ISettingsModel
{
    public static string SectionId => "general";
    public bool HideInFullscreen { get; set; } = true;

    /// <summary>Hidden by the user (tray, quick panel, hotkey or API). Important notifications still show.</summary>
    public bool Hidden { get; set; }

    /// <summary>Ctrl+Alt+H hides / shows the island from any app.</summary>
    public bool HideHotkey { get; set; } = true;

    /// <summary>Settings shows the fine-tuning rows (springs, ports, folders...) too.</summary>
    public bool ShowAdvanced { get; set; }
}

public sealed class TimerSettings : ISettingsModel
{
    public static string SectionId => "timer";
    public List<int> Presets { get; set; } = [1, 5, 10, 25];
    public bool PlaySound { get; set; } = true;
}

public sealed class BatterySettings : ISettingsModel
{
    public static string SectionId => "battery";
    public bool Enabled { get; set; } = true;
    public bool ShowChargingFlash { get; set; } = true;
    public List<int> LowThresholds { get; set; } = [5, 10, 20];
}

public sealed class MediaSettings : ISettingsModel
{
    public static string SectionId => "media";
    public bool Enabled { get; set; } = true;
    public int PausedLingerSeconds { get; set; } = 90;

    /// <summary>Time-synced lyrics from lrclib.net (sends the song title, artist and length).</summary>
    public bool Lyrics { get; set; } = true;
}

public sealed class VolumeSettings : ISettingsModel
{
    public static string SectionId => "volume";
    public bool Enabled { get; set; } = true;
}

public sealed class ClaudeSettings : ISettingsModel
{
    public static string SectionId => "claude";
    public bool Enabled { get; set; } = true;
}

public sealed class FileShelfSettings : ISettingsModel
{
    public static string SectionId => "fileShelf";
    public bool Enabled { get; set; } = true;
    public bool ShowPill { get; set; } = true;
    public int MaxItems { get; set; } = 30;
}

public sealed class DownloadSettings : ISettingsModel
{
    public static string SectionId => "downloads";
    public bool Enabled { get; set; } = true;
    public bool AddToShelf { get; set; }
}

public sealed class ApiSettings : ISettingsModel
{
    public static string SectionId => "api";
    public bool Enabled { get; set; } = true;
    public int Port { get; set; } = 5179;
}

public sealed class UpdateSettings : ISettingsModel
{
    public static string SectionId => "update";
    public bool AutoUpdate { get; set; } = true;
}

/// <summary>How the island looks. Applied live by <see cref="ThemeManager"/>; presets live in <see cref="ThemePresets"/>.</summary>
/// <summary>Island motion effects. All on by default; turning one off restores the plain behaviour.</summary>
public sealed class MotionSettings : ISettingsModel
{
    public static string SectionId => "motion";

    /// <summary>Cross-morph (blur + fade) from the old content into the new one when the activity changes.</summary>
    public bool Morphing { get; set; } = true;

    /// <summary>The capsule stretches along the direction it is growing, then settles.</summary>
    public bool SquashStretch { get; set; } = true;

    /// <summary>A second running activity splits off into a bubble beside the island.</summary>
    public bool SplitMerge { get; set; } = true;

    /// <summary>The open island tilts toward the pointer, content moving more than the capsule.</summary>
    public bool ParallaxTilt { get; set; } = true;

    /// <summary>Hiding shrinks the island into a dot that pops away (instead of fading it out).</summary>
    public bool ShrinkToHide { get; set; } = true;

    // The island's springs are physics, not durations (see SpringParams). Defaults are the original feel.

    /// <summary>Weight of the island in percent of 1 (50–300). Heavier carries more momentum: slower, swings further.</summary>
    public int Mass { get; set; } = 100;

    /// <summary>How hard the spring pulls toward the target (100–600). Stiffer is faster.</summary>
    public int Stiffness { get; set; } = 320;

    /// <summary>Friction (5–60). Less bounces more; around 2·√(stiffness·mass) there's no overshoot at all.</summary>
    public int Damping { get; set; } = 26;
}

public sealed class ThemeSettings : ISettingsModel
{
    public static string SectionId => "theme";

    /// <summary>Name of the preset last chosen, or "Custom" once something was changed by hand.</summary>
    public string Preset { get; set; } = "Dark";

    /// <summary>Solid, Gradient, Mesh or Glass (see <see cref="ThemeEffects"/>).</summary>
    public string Effect { get; set; } = ThemeEffects.Solid;

    public string Background { get; set; } = "#000000";

    /// <summary>Background opacity in percent (30–100): how much of the desktop shows through.</summary>
    public int Opacity { get; set; } = 100;

    public string GradientTo { get; set; } = "#1B2A6B";
    public int GradientAngle { get; set; } = 135;

    /// <summary>The four blob colours of the mesh gradient (on top of <see cref="Background"/>).</summary>
    public List<string> MeshColors { get; set; } = ["#FF6B9D", "#C44BFF", "#4B7BFF", "#2EE6D6"];

    /// <summary>"Mossy": a fine grain over the background.</summary>
    public bool Texture { get; set; }
    public int TextureStrength { get; set; } = 4;

    /// <summary>Slowly moves gradient / mesh colours.</summary>
    public bool AnimateColors { get; set; }
    public int AnimationSeconds { get; set; } = 12;

    public bool UseWindowsAccent { get; set; }
    public string Accent { get; set; } = "#D97757";
    public string Green { get; set; } = "#34C759";
    public string Orange { get; set; } = "#FF9F0A";
    public string Red { get; set; } = "#FF453A";

    /// <summary>The island takes on a wash of the current activity's colour (album art, timer orange…).</summary>
    public bool ActivityColours { get; set; } = true;

    /// <summary>
    /// How strong that wash is, 0..1. Clamped when set, so an out-of-range value in settings.json loads as the
    /// nearest valid one (and a non-number as the default).
    /// </summary>
    public double ColourStrength
    {
        get => _colourStrength;
        set => _colourStrength = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : DefaultColourStrength;
    }

    public const double DefaultColourStrength = 0.4;
    private double _colourStrength = DefaultColourStrength;

    /// <summary>Island size in percent (80–130).</summary>
    public int Scale { get; set; } = 100;

    /// <summary>Corner radius of the expanded island.</summary>
    public int CornerRadius { get; set; } = 36;

    /// <summary>Empty = the default UI font.</summary>
    public string Font { get; set; } = "";
}

public static class ThemeEffects
{
    public const string Solid = "Solid";
    public const string Gradient = "Gradient";
    public const string Mesh = "Mesh";

    /// <summary>
    /// iOS-style frosted glass: a see-through tint with a fine frost grain, a bright rim and a top highlight.
    /// Not a live blur: Windows 11 draws its blur APIs as a solid box over overlay windows like the island.
    /// </summary>
    public const string Glass = "Glass";

    /// <summary>Older name of the see-through look; read as <see cref="Glass"/>.</summary>
    public const string Acrylic = "Acrylic";

    public static readonly string[] All = [Solid, Gradient, Mesh, Glass];

    /// <summary>A saved effect as one of <see cref="All"/> (older "Acrylic" is now Glass; unknown is Solid).</summary>
    public static string Normalize(string? effect) => effect switch
    {
        Acrylic => Glass,
        _ when All.Contains(effect) => effect!,
        _ => Solid,
    };
}

/// <summary>
/// Ready-made looks. A preset sets the colours and effect only; size, corners and font stay as the user set them.
/// Every preset keeps the text and accents readable (see ThemeManager's contrast checks).
/// </summary>
public static class ThemePresets
{
    public const string Custom = "Custom";

    public static readonly string[] Names = ["Dark", "Graphite", "Light", "Glass", "Glass Light", "Midnight", "Aurora", "Sunset"];

    /// <summary>Returns false (and changes nothing) for an unknown name.</summary>
    public static bool Apply(string name, ThemeSettings t)
    {
        var defaults = new ThemeSettings();
        void Look(string effect, string background, int opacity = 100, string? accent = null)
        {
            t.Effect = effect;
            t.Background = background;
            t.Opacity = opacity;
            t.Texture = false;
            t.AnimateColors = false;
            t.Accent = accent ?? defaults.Accent;
            t.Green = defaults.Green;
            t.Orange = defaults.Orange;
            t.Red = defaults.Red;
        }

        switch (name)
        {
            case "Dark":
                Look(ThemeEffects.Solid, "#000000");
                break;
            case "Graphite":
                Look(ThemeEffects.Solid, "#1C1C1E");
                break;
            case "Light":
                Look(ThemeEffects.Solid, "#F5F5F7", accent: "#C25A34");
                break;
            case "Glass":
                Look(ThemeEffects.Glass, "#000000", 60);
                break;
            case "Glass Light":
                Look(ThemeEffects.Glass, "#FFFFFF", 72, accent: "#C25A34");
                break;
            case "Midnight":
                Look(ThemeEffects.Gradient, "#0A0F24");
                t.GradientTo = "#1E2A5E";
                t.GradientAngle = 120;
                break;
            case "Aurora":
                Look(ThemeEffects.Mesh, "#070B14");
                t.MeshColors = ["#1FA38A", "#2E5FAF", "#6A4FA0", "#1C8FB3"];
                t.AnimateColors = true;
                t.AnimationSeconds = 20;
                break;
            case "Sunset":
                Look(ThemeEffects.Gradient, "#2A1533", accent: "#FF9F7A");
                t.GradientTo = "#7A3B52";
                t.GradientAngle = 135;
                break;
            default:
                return false;
        }
        t.Preset = name;
        return true;
    }
}
