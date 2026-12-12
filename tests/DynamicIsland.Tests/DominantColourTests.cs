using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Core;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class DominantColourTests
{
    /// <summary>A BGRA bitmap whose pixel i gets <paramref name="paint"/>(x, y).</summary>
    private static BitmapSource Bitmap(int width, int height, Func<int, int, Color> paint)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var c = paint(x, y);
            var i = (y * width + x) * 4;
            pixels[i] = c.B;
            pixels[i + 1] = c.G;
            pixels[i + 2] = c.R;
            pixels[i + 3] = c.A;
        }
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static double HueOf(Color c)
    {
        var max = Math.Max(c.R, Math.Max(c.G, c.B));
        var min = Math.Min(c.R, Math.Min(c.G, c.B));
        double d = max - min;
        var h = max == c.R ? (c.G - c.B) / d % 6 : max == c.G ? (c.B - c.R) / d + 2 : (c.R - c.G) / d + 4;
        h *= 60;
        return h < 0 ? h + 360 : h;
    }

    [Fact]
    public void A_solid_colour_is_its_own_dominant_colour()
    {
        var purple = Color.FromRgb(0x5B, 0x3F, 0xC4);
        var found = DominantColour.From(Bitmap(16, 16, (_, _) => purple));
        Assert.NotNull(found);
        Assert.InRange(HueOf(found.Value), HueOf(purple) - 4, HueOf(purple) + 4);
        // A little more saturated, same brightness.
        Assert.Equal(purple.B, found.Value.B);
        Assert.True(found.Value.R <= purple.R && found.Value.G <= purple.G);
    }

    [Theory]
    [InlineData(0x00, 0x00, 0x00)]
    [InlineData(0xFF, 0xFF, 0xFF)]
    [InlineData(0x80, 0x80, 0x80)]
    [InlineData(0x20, 0x10, 0x18)] // near-black with a hint of colour
    public void Black_white_and_grey_have_no_colour(byte r, byte g, byte b) =>
        Assert.Null(DominantColour.From(Bitmap(16, 16, (_, _) => Color.FromRgb(r, g, b))));

    [Fact]
    public void Greys_are_ignored_in_favour_of_the_colour()
    {
        // A grey cover with a blue stripe: the stripe is the colour.
        var blue = Color.FromRgb(0x0A, 0x84, 0xFF);
        var found = DominantColour.From(Bitmap(20, 20, (x, _) => x < 3 ? blue : Color.FromRgb(0x77, 0x77, 0x77)));
        Assert.NotNull(found);
        Assert.InRange(HueOf(found.Value), HueOf(blue) - 6, HueOf(blue) + 6);
    }

    [Fact]
    public void The_bigger_hue_wins()
    {
        var red = Color.FromRgb(0xE0, 0x30, 0x30);
        var green = Color.FromRgb(0x30, 0xC0, 0x50);
        var found = DominantColour.From(Bitmap(20, 20, (x, _) => x < 13 ? red : green));
        Assert.NotNull(found);
        Assert.True(found.Value.R > found.Value.G * 2, $"expected red, got {found}");
    }

    [Fact]
    public void Large_pictures_are_downsampled()
    {
        var orange = Color.FromRgb(0xFF, 0x9F, 0x0A);
        var found = DominantColour.From(Bitmap(300, 200, (x, y) => (x + y) % 7 == 0 ? Colors.Black : orange));
        Assert.NotNull(found);
        Assert.InRange(HueOf(found.Value), HueOf(orange) - 6, HueOf(orange) + 6);
    }

    [Fact]
    public void Transparent_and_missing_pictures_have_no_colour()
    {
        Assert.Null(DominantColour.From(Bitmap(8, 8, (_, _) => Color.FromArgb(0, 0xFF, 0, 0))));
        Assert.Null(DominantColour.From(null));
    }

    [Fact]
    public void Other_pixel_formats_are_converted()
    {
        var pixels = new byte[8 * 8 * 3];
        for (var i = 0; i < pixels.Length; i += 3)
        {
            pixels[i] = 0x34; // RGB24: R, G, B
            pixels[i + 1] = 0xC7;
            pixels[i + 2] = 0x59;
        }
        var rgb = BitmapSource.Create(8, 8, 96, 96, PixelFormats.Rgb24, null, pixels, 8 * 3);
        rgb.Freeze();
        var found = DominantColour.From(rgb);
        Assert.NotNull(found);
        Assert.True(found.Value.G > found.Value.R && found.Value.G > found.Value.B);
    }

    [Fact]
    public async Task Works_off_the_ui_thread()
    {
        var art = Bitmap(64, 64, (_, _) => Color.FromRgb(0xB0, 0x8C, 0xFF));
        var found = await Task.Run(() => DominantColour.From(art));
        Assert.NotNull(found);
    }

    [Fact]
    public void Saturate_keeps_brightness_and_grey_stays_grey()
    {
        Assert.Equal(Color.FromRgb(0x80, 0x80, 0x80), DominantColour.Saturate(Color.FromRgb(0x80, 0x80, 0x80), 1.5));
        var c = DominantColour.Saturate(Color.FromRgb(200, 100, 100), 1.2);
        Assert.Equal(200, c.R);
        Assert.Equal(80, c.G);
    }
}
