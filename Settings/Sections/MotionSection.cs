using DynamicIsland.Core.Settings;

namespace DynamicIsland.Settings.Sections;

/// <summary>How the island moves. Every change applies live.</summary>
public sealed class MotionSection(SettingsStore store) : SettingsSection<MotionSettings>(store)
{
    public override string Title => "Motion";
    public override string Icon => "";

    public override IEnumerable<SettingItem> Build()
    {
        yield return Advanced(Number("Mass", "How heavy the island feels: more momentum, so it swings further and settles slower",
            m => m.Mass, (m, v) => m.Mass = v, 50, 300, 10, "%"));
        yield return Advanced(Number("Stiffness", "How hard the spring pulls it to its new shape (higher is snappier)",
            m => m.Stiffness, (m, v) => m.Stiffness = v, 100, 600, 20));
        yield return Advanced(Number("Damping", "Friction that calms the bounce (lower is bouncier)",
            m => m.Damping, (m, v) => m.Damping = v, 5, 60, 1));
        yield return Toggle("Squash & stretch", "The island stretches the way it's growing, like jelly",
            m => m.SquashStretch, (m, v) => m.SquashStretch = v);
        yield return Toggle("Morphing", "Old content blurs and melts into the new one when the activity changes",
            m => m.Morphing, (m, v) => m.Morphing = v);
        yield return Toggle("Split & merge", "A second activity (e.g. a timer while music plays) splits off into a bubble",
            m => m.SplitMerge, (m, v) => m.SplitMerge = v);
        yield return Toggle("Parallax & tilt", "The open island leans toward the pointer",
            m => m.ParallaxTilt, (m, v) => m.ParallaxTilt = v);
        yield return Toggle("Shrink to hide", "Hiding shrinks the island into a dot that pops away, instead of fading it",
            m => m.ShrinkToHide, (m, v) => m.ShrinkToHide = v);
    }
}
