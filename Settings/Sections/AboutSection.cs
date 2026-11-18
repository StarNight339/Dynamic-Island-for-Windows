using System.Diagnostics;
using System.IO;
using DynamicIsland.Core;
using DynamicIsland.Core.Settings;

namespace DynamicIsland.Settings.Sections;

public sealed class AboutSection(SettingsStore store, Updater updater) : SettingsSection<UpdateSettings>(store)
{
    public override string Title => "About";
    public override string Icon => "";

    public override IEnumerable<SettingItem> Build()
    {
        yield return new InfoItem { Label = "Version", Get = () => Updater.DisplayVersion };
        yield return Toggle("Update automatically",
            Updater.CanSelfUpdate
                ? "Install new versions from GitHub and restart the app"
                : "Only the downloaded single-file app updates itself",
            m => m.AutoUpdate, (m, v) => m.AutoUpdate = v);
        yield return new ActionItem
        {
            Label = "Check for updates",
            ButtonText = "Check",
            Run = () => _ = updater.CheckAsync(manual: true),
        };
        yield return new InfoItem { Label = "Settings file", IsAdvanced = true, Get = () => Store.FilePath };
        yield return new ActionItem
        {
            Label = "Settings folder", IsAdvanced = true,
            ButtonText = "Open",
            Run = () =>
            {
                var dir = Path.GetDirectoryName(Store.FilePath)!;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            },
        };
        yield return new ActionItem
        {
            Label = "Error log", IsAdvanced = true,
            Description = "Errors the app recovered from (or crashed on). Attach it when reporting a bug",
            ButtonText = "Open",
            Run = () =>
            {
                if (File.Exists(CrashLog.FilePath))
                {
                    Process.Start(new ProcessStartInfo(CrashLog.FilePath) { UseShellExecute = true });
                    return;
                }
                var dir = Path.GetDirectoryName(CrashLog.FilePath)!;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            },
        };
    }
}
