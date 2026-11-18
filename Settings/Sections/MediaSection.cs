using DynamicIsland.Core.Settings;

namespace DynamicIsland.Settings.Sections;

public sealed class MediaSection(SettingsStore store) : SettingsSection<MediaSettings>(store)
{
    public override string Title => "Media";
    public override string Icon => "\uE8D6";

    public override IEnumerable<SettingItem> Build()
    {
        yield return Toggle("Now playing", "Spotify, browsers and other apps using Windows media controls",
            m => m.Enabled, (m, v) => m.Enabled = v, primary: true);
        yield return Toggle("Lyrics", "Synced lyrics while a song plays, from lrclib.net (sends the title, artist and length)",
            m => m.Lyrics, (m, v) => m.Lyrics = v);
        yield return Advanced(Number("Keep after pausing", "How long a paused track stays on the island",
            m => m.PausedLingerSeconds, (m, v) => m.PausedLingerSeconds = v, 0, 600, 15, "s"));
    }
}
