using DynamicIsland.Core;
using DynamicIsland.Views;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>The island's window must hold its largest shape, or the edges get cut off.</summary>
public sealed class WindowSizeTests
{
    [Fact]
    public void Largest_island_stretched_with_ears_fits_the_window()
    {
        // Squash & stretch: up to MaxStrain taller and half of it wider; the open notch's ears stick out both sides.
        var width = IslandView.LargeWidth * (1 + IslandWindow.MaxStrain / 2) + 2 * IslandWindow.EarOpen;
        var height = NotchGeometry.FloatGap + ApiItemView.LargeMaxHeight * (1 + IslandWindow.MaxStrain);

        Assert.True(width <= IslandWindow.BaseWidth, $"needs {width:F1} wide, window is {IslandWindow.BaseWidth}");
        Assert.True(height <= IslandWindow.BaseHeight, $"needs {height:F1} high, window is {IslandWindow.BaseHeight}");
    }

    [Fact]
    public void Large_island_with_split_bubble_fits_the_window()
    {
        // Capsule and bubble are centred as a pair; the bubble (36, overshooting to 1.1×) sits a gap plus an ear away.
        const double bubble = 36 * 1.1;
        var pair = IslandView.LargeWidth + IslandWindow.BubbleGap + IslandWindow.EarCompact + bubble;

        Assert.True(pair <= IslandWindow.BaseWidth, $"needs {pair:F1} wide, window is {IslandWindow.BaseWidth}");
    }
}
