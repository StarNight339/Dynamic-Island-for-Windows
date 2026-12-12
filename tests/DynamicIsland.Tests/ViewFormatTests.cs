using DynamicIsland.Views;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class ViewFormatTests
{
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(1000L, "1000 B")]
    [InlineData(3 * 1024L, "3 KB")]
    [InlineData(412 * 1024L, "412 KB")]
    [InlineData(20237516L, "19.3 MB")]
    [InlineData(5L * 1024 * 1024 * 1024, "5 GB")]
    public void Shelf_tiles_show_a_short_file_size(long bytes, string expected) =>
        Assert.Equal(expected, FileShelfView.FormatSize(bytes).Replace(',', '.'));
}
