using System.Windows;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class ControlsTests
{
    [Fact]
    public void Controls_keep_the_keyed_styles_the_editors_use() => Sta.Run(() =>
    {
        var controls = (ResourceDictionary)Application.LoadComponent(
            new Uri("/DynamicIsland;component/Themes/Controls.xaml", UriKind.Relative));
        // Looked up by name from SettingItems, the settings window and the quick panel.
        foreach (var key in new[]
                 {
                     "ToggleSwitch", "SettingsSlider", "SettingsTextBox", "SettingsButton", "SettingsIconButton",
                     "ChoiceChip", "ValueChip", "ChipRemoveButton", "InfoText",
                 })
            Assert.IsType<Style>(controls[key]);
    });
}
