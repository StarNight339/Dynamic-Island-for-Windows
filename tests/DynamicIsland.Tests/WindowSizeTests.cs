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
    public void Widest_compact_island_with_split_bubble_fits_the_window()
    {
        // The bubble only splits off a compact island; the widest is 360 (lyrics or a progress ring). Capsule and
        // bubble are centred as a pair: both ears, the gap (8, plus 10 more when attached) and the bubble overshooting
        // to 1.1×.
        const double bubble = 36 * 1.1;
        var pair = IslandWindow.EarCompact + ApiItemView.RingCompactWidth + IslandWindow.BubbleGap + 10
                   + IslandWindow.EarCompact + bubble;

        Assert.True(pair <= IslandWindow.BaseWidth, $"needs {pair:F1} wide, window is {IslandWindow.BaseWidth}");
    }
}
