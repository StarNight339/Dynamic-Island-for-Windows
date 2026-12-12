using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Core;
using Xunit;

namespace DynamicIsland.Tests;

public class ImageAndBrushTests
{
    // 1x1 PNG.
    private const string Png =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    [Fact]
    public async Task Data_uri_png_loads_frozen()
    {
        var image = await ImageLoader.LoadAsync("data:image/png;base64," + Png);
        Assert.NotNull(image);
        Assert.False(image.IsAnimated);
        Assert.True(image.Still.IsFrozen); // has to be, it's handed from the API thread to the UI thread
    }

    [Fact]
    public async Task Local_file_loads()
    {
        var path = Path.Combine(Path.GetTempPath(), $"di-test-{Guid.NewGuid():N}.png");
        await File.WriteAllBytesAsync(path, Convert.FromBase64String(Png));
        try { Assert.NotNull(await ImageLoader.LoadAsync(path)); }
        finally { File.Delete(path); }
    }

    /// <summary>A grey picture of the given size, encoded (PNG, or a GIF with <paramref name="frames"/> frames) as a data: URI.</summary>
    private static string Encoded(int width, int height, int frames = 1)
    {
        BitmapEncoder encoder = frames > 1 ? new GifBitmapEncoder() : new PngBitmapEncoder();
        for (var i = 0; i < frames; i++)
        {
            var pixels = new byte[width * height * 4];
            Array.Fill(pixels, (byte)(0x40 + i * 0x20));
            encoder.Frames.Add(BitmapFrame.Create(
                BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));
        }
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return (frames > 1 ? "data:image/gif;base64," : "data:image/png;base64,") + Convert.ToBase64String(stream.ToArray());
    }

    private static (int Width, int Height) Pixels(ImageSource image)
    {
        var bitmap = Assert.IsAssignableFrom<BitmapSource>(image);
        return (bitmap.PixelWidth, bitmap.PixelHeight);
    }

    [Theory]
    [InlineData(300, 1200, 128)] // tall: the height is capped, not just the width
    [InlineData(1200, 300, 128)]
    [InlineData(2000, 3000, ImageLoader.HeroDecodeSize)]
    public async Task Still_fits_a_box_of_the_decode_size(int width, int height, int decodeSize)
    {
        var image = await ImageLoader.LoadAsync(Encoded(width, height), decodeSize);
        Assert.NotNull(image);
        var (w, h) = Pixels(image.Still);
        Assert.Equal(decodeSize, Math.Max(w, h));
        Assert.Equal((double)width / height, (double)w / h, 1); // keeps its shape
    }

    [Fact]
    public async Task Small_still_is_not_blown_up()
    {
        var image = await ImageLoader.LoadAsync(Encoded(40, 20), ImageLoader.HeroDecodeSize);
        Assert.Equal((40, 20), Pixels(image!.Still));
    }

    [Fact]
    public async Task Animated_hero_frames_are_capped_smaller_than_a_still()
    {
        var image = await ImageLoader.LoadAsync(Encoded(600, 1000, frames: 3), ImageLoader.HeroDecodeSize);
        Assert.NotNull(image);
        Assert.True(image.IsAnimated);
        foreach (var frame in image.Frames!)
        {
            var (w, h) = Pixels(frame);
            Assert.Equal(ImageLoader.MaxAnimatedSide, Math.Max(w, h));
        }
    }

    [Fact]
    public void Animated_frames_fit_the_memory_budget()
    {
        var (w, h) = ImageLoader.ScaledSize(2048, 2048, ImageLoader.MaxAnimatedSide);
        Assert.Equal((440, 440), (w, h));
        Assert.Equal((100, 50), ImageLoader.ScaledSize(100, 50, ImageLoader.MaxAnimatedSide)); // never blown up
        // Even at the largest frame size a fair number of frames fit.
        Assert.InRange(ImageLoader.MaxFrameBytesTotal / (4L * w * h), 60, 300);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"C:\does\not\exist.png")]
    [InlineData("data:image/png;base64,!!!not base64!!!")]
    [InlineData("data:image/png;base64,aGVsbG8=")] // valid base64, not an image
    public async Task Bad_sources_return_null(string? source) => Assert.Null(await ImageLoader.LoadAsync(source));

    [Theory]
    [InlineData("#34C759", 0xFF, 0x34, 0xC7, 0x59)]
    [InlineData("#8034C759", 0x80, 0x34, 0xC7, 0x59)]
    [InlineData("Red", 0xFF, 0xFF, 0x00, 0x00)]
    public void ParseBrush_valid(string value, byte a, byte r, byte g, byte b) => Sta.Run(() =>
    {
        var brush = Assert.IsType<SolidColorBrush>(Notifier.ParseBrush(value, Brushes.Black));
        Assert.Equal(Color.FromArgb(a, r, g, b), brush.Color);
        Assert.True(brush.IsFrozen);
    });

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#XYZ")]
    [InlineData("not a colour")]
    public void ParseBrush_invalid_uses_fallback(string? value) => Sta.Run(() =>
    {
        var fallback = Brushes.Teal;
        Assert.Same(fallback, Notifier.ParseBrush(value, fallback));
    });
}
