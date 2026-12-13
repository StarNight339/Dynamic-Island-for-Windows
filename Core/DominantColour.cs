using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Core;

/// <summary>
/// The colour a picture (album art) is "about": its most present vivid hue. Small enough to run per track; frozen
/// sources can be read from any thread.
/// </summary>
public static class DominantColour
{
    /// <summary>The picture is sampled at most this many pixels across (and down).</summary>
    private const int SampleSize = 24;

    private const int HueBuckets = 12;
    private const double MinValue = 0.18;      // darker than this is near-black: no colour to speak of
    private const double MinSaturation = 0.22; // greys and near-white
    private const double MinShare = 0.03;      // a hue needs this much of the picture's pixel weight to count
    private const double SaturationBoost = 1.15;

    /// <summary>
    /// The dominant vivid colour of <paramref name="source"/>, a little more saturated than the pixels themselves,
    /// or null when the picture has no usable colour (black and white, greys, transparent, unreadable).
    /// </summary>
    public static Color? From(BitmapSource? source)
    {
        if (source is null || source.PixelWidth < 1 || source.PixelHeight < 1) return null;
        byte[] pixels;
        int width, height;
        try
        {
            (pixels, width, height) = Sample(source);
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException
                                       or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
        return FromPixels(pixels, width, height);
    }

    /// <summary>The same for raw BGRA32 pixels (premultiplied or not; only opaque-ish pixels count).</summary>
    internal static Color? FromPixels(byte[] bgra, int width, int height)
    {
        var weight = new double[HueBuckets];
        var r = new double[HueBuckets];
        var g = new double[HueBuckets];
        var b = new double[HueBuckets];
        var count = 0;

        for (var i = 0; i + 3 < bgra.Length && i / 4 < width * height; i += 4)
        {
            if (bgra[i + 3] < 128) continue; // mostly transparent
            count++;
            var (bl, gr, rd) = (bgra[i], bgra[i + 1], bgra[i + 2]);
            var max = Math.Max(rd, Math.Max(gr, bl));
            var min = Math.Min(rd, Math.Min(gr, bl));
            var value = max / 255.0;
            var saturation = max == 0 ? 0 : (max - min) / (double)max;
            if (value < MinValue || saturation < MinSaturation) continue;

            var bucket = (int)(Hue(rd, gr, bl, max, min) / 360 * HueBuckets) % HueBuckets;
            var w = saturation * value; // vivid pixels speak louder
            weight[bucket] += w;
            r[bucket] += rd * w;
            g[bucket] += gr * w;
            b[bucket] += bl * w;
        }
        if (count == 0) return null;

        var best = 0;
        for (var k = 1; k < HueBuckets; k++)
            if (weight[k] > weight[best]) best = k;
        if (weight[best] < MinShare * count) return null;

        var avg = Color.FromRgb(
            (byte)Math.Round(r[best] / weight[best]),
            (byte)Math.Round(g[best] / weight[best]),
            (byte)Math.Round(b[best] / weight[best]));
        return Saturate(avg, SaturationBoost);
    }

    /// <summary>The picture as BGRA32, scaled down to at most <see cref="SampleSize"/> square.</summary>
    private static (byte[] Pixels, int Width, int Height) Sample(BitmapSource source)
    {
        BitmapSource bitmap = source;
        if (bitmap.PixelWidth > SampleSize || bitmap.PixelHeight > SampleSize)
        {
            var scale = Math.Min((double)SampleSize / bitmap.PixelWidth, (double)SampleSize / bitmap.PixelHeight);
            bitmap = new TransformedBitmap(bitmap, new ScaleTransform(scale, scale));
        }
        if (bitmap.Format != PixelFormats.Bgra32 && bitmap.Format != PixelFormats.Pbgra32)
            bitmap = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);

        var width = bitmap.PixelWidth;
        var height = bitmap.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);
        return (pixels, width, height);
    }

    private static double Hue(byte r, byte g, byte b, byte max, byte min)
    {
        double d = max - min;
        if (d == 0) return 0;
        double h = max == r ? (g - b) / d % 6
            : max == g ? (b - r) / d + 2
            : (r - g) / d + 4;
        h *= 60;
        return h < 0 ? h + 360 : h;
    }

    /// <summary>Pushes the channels away from the colour's grey by <paramref name="factor"/>, keeping hue and brightness.</summary>
    internal static Color Saturate(Color c, double factor)
    {
        var max = Math.Max(c.R, Math.Max(c.G, c.B));
        byte Push(byte v) => (byte)Math.Clamp(Math.Round(max - (max - v) * factor), 0, 255);
        return Color.FromRgb(Push(c.R), Push(c.G), Push(c.B));
    }
}
