using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Core;

/// <summary>A notification image: a still, or an animated GIF (<see cref="Frames"/> + per-frame <see cref="Delays"/>).</summary>
public sealed record NotifyImage(ImageSource Still, ImageSource[]? Frames = null, TimeSpan[]? Delays = null)
{
    public bool IsAnimated => Frames is { Length: > 1 };
}

/// <summary>
/// Loads notification images from an http(s) URL, a local file path, or a data: URI.
/// Returns frozen images (safe to hand across threads), or null if it can't be loaded.
/// </summary>
public static class ImageLoader
{
    private const long MaxBytes = 5 * 1024 * 1024;
    private const int DecodeSize = 128; // badge is 48 DIPs; enough for 200% scaling

    /// <summary>Decode size (largest side) for a title wordmark (up to 160 DIPs wide).</summary>
    public const int WordmarkDecodeSize = 320;

    /// <summary>Decode size (largest side) for a hero picture (up to 440 Ã— 160 DIPs).</summary>
    public const int HeroDecodeSize = 880;
    private const int MaxFrames = 300;

    /// <summary>
    /// Animated GIFs keep every frame in memory, so their frames are decoded smaller than a still (a hero GIF at
    /// 440 px instead of 880; badges and wordmarks are smaller anyway) and only as many frames are kept as fit
    /// <see cref="MaxFrameBytesTotal"/> (64 MB: about 85 frames of a square 440 px GIF, all 300 of a badge).
    /// </summary>
    internal const int MaxAnimatedSide = 440;
    internal const long MaxFrameBytesTotal = 64L * 1024 * 1024;

    // The GIF header's canvas size is attacker/sender controlled (a few KB can claim 65535x65535). Compositing works
    // on a full-size canvas per frame, so cap the side and the total pixels across all frames.
    private const int MaxGifSide = 2048;
    private const long MaxGifPixelsTotal = 64L * 1024 * 1024;
    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        // Some hosts (e.g. Wikimedia) reject requests without a User-Agent with 403.
        http.DefaultRequestHeaders.UserAgent.ParseAdd("DynamicIsland/1.0");
        return http;
    }

    /// <param name="decodeSize">
    /// The picture is decoded so its largest side is at most this many pixels (badges use the default); smaller
    /// pictures keep their size. Animated GIF frames are capped at <see cref="MaxAnimatedSide"/>.
    /// </param>
    public static async Task<NotifyImage?> LoadAsync(string? source, int decodeSize = DecodeSize)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        try
        {
            var bytes = await ReadBytesAsync(source.Trim());
            return bytes is null ? null : DecodeGif(bytes, decodeSize) ?? new NotifyImage(Decode(bytes, decodeSize));
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException
                                       or FormatException or NotSupportedException or UnauthorizedAccessException
                                       or ArgumentException or InvalidOperationException or OverflowException)
        {
            return null; // fall back to the icon rather than failing the whole notification
        }
    }

    private static async Task<byte[]?> ReadBytesAsync(string source)
    {
        if (source.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var comma = source.IndexOf(',');
            return comma < 0 ? null : Convert.FromBase64String(source[(comma + 1)..]);
        }

        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxBytes) return null;
            var data = await response.Content.ReadAsByteArrayAsync();
            return data.Length > MaxBytes ? null : data;
        }

        var path = uri?.IsFile == true ? uri.LocalPath : Environment.ExpandEnvironmentVariables(source);
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > MaxBytes) return null;
        return await File.ReadAllBytesAsync(path);
    }

    /// <summary>
    /// Decodes a still so its largest side is at most <paramref name="decodeSize"/> pixels (never upscaled). WPF can
    /// only shrink one side while decoding, so the header's size is read first to pick the width or the height.
    /// </summary>
    private static ImageSource Decode(byte[] bytes, int decodeSize)
    {
        var (width, height) = PixelSize(bytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        if (Math.Max(width, height) > decodeSize)
        {
            if (height > width) bmp.DecodePixelHeight = decodeSize;
            else bmp.DecodePixelWidth = decodeSize;
        }
        bmp.StreamSource = new MemoryStream(bytes);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    /// <summary>The first frame's size in pixels, read from the header without decoding the pixels.</summary>
    private static (int Width, int Height) PixelSize(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.None);
        var frame = decoder.Frames[0];
        return (frame.PixelWidth, frame.PixelHeight);
    }

    /// <summary>
    /// Composites a multi-frame GIF into full frames (GIF frames are partial patches with a disposal mode).
    /// Works on raw pixel arrays so it can run off the UI thread. Returns null for non-GIF / single-frame images.
    /// </summary>
    private static NotifyImage? DecodeGif(byte[] bytes, int decodeSize)
    {
        if (bytes.Length < 6 || bytes[0] != 'G' || bytes[1] != 'I' || bytes[2] != 'F') return null;

        var decoder = new GifBitmapDecoder(new MemoryStream(bytes), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count < 2) return null;

        int width = Query<ushort?>(decoder.Metadata, "/logscrdesc/Width") ?? decoder.Frames[0].PixelWidth;
        int height = Query<ushort?>(decoder.Metadata, "/logscrdesc/Height") ?? decoder.Frames[0].PixelHeight;
        if (width <= 0 || height <= 0 || width > MaxGifSide || height > MaxGifSide)
            return null; // too big to animate; Decode() still shows the first frame, downscaled while decoding

        var canvas = new int[width * height];
        int[]? restore = null;

        // Frames are kept at most this big; the budgets bound the compositing work (full canvas per frame) and the
        // memory the scaled frames keep.
        decodeSize = Math.Min(decodeSize, MaxAnimatedSide);
        var (frameW, frameH) = ScaledSize(width, height, decodeSize);
        var budget = (int)Math.Max(2, Math.Min(MaxGifPixelsTotal / ((long)width * height),
            MaxFrameBytesTotal / (4L * frameW * frameH)));
        var count = Math.Min(Math.Min(decoder.Frames.Count, MaxFrames), budget);
        var frames = new ImageSource[count];
        var delays = new TimeSpan[count];
        (int X, int Y, int W, int H, byte Disposal) prev = default;

        for (var i = 0; i < count; i++)
        {
            // Undo the previous frame per its disposal mode: 2 = clear to transparent, 3 = restore what was under it.
            if (prev.Disposal == 2) FillRect(canvas, width, height, prev.X, prev.Y, prev.W, prev.H);
            else if (prev.Disposal == 3 && restore is not null) Array.Copy(restore, canvas, canvas.Length);

            var frame = decoder.Frames[i];
            var meta = frame.Metadata as BitmapMetadata;
            int x = Query<ushort?>(meta, "/imgdesc/Left") ?? 0;
            int y = Query<ushort?>(meta, "/imgdesc/Top") ?? 0;
            var disposal = Query<byte?>(meta, "/grctlext/Disposal") ?? (byte)0;
            var delay = Query<ushort?>(meta, "/grctlext/Delay") ?? 0;
            delays[i] = TimeSpan.FromMilliseconds(delay < 2 ? 100 : delay * 10); // browsers treat 0-1 as 100ms

            if (disposal == 3) restore = (int[])canvas.Clone();

            var src = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
            var pixels = new int[src.PixelWidth * src.PixelHeight];
            src.CopyPixels(pixels, src.PixelWidth * 4, 0);
            for (var row = 0; row < src.PixelHeight; row++)
            {
                var cy = y + row;
                if (cy >= height) break;
                for (var col = 0; col < src.PixelWidth; col++)
                {
                    var cx = x + col;
                    if (cx >= width) break;
                    var p = pixels[row * src.PixelWidth + col];
                    if ((uint)p >> 24 != 0) canvas[cy * width + cx] = p; // GIF transparency is on/off
                }
            }

            frames[i] = Scale(decodeSize, BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, canvas, width * 4));
            prev = (x, y, frame.PixelWidth, frame.PixelHeight, disposal);
        }

        return new NotifyImage(frames[0], frames, delays);
    }

    /// <summary>The size a <paramref name="width"/> Ã— <paramref name="height"/> frame is scaled to by <see cref="Scale"/>.</summary>
    internal static (int Width, int Height) ScaledSize(int width, int height, int decodeSize)
    {
        var factor = Math.Min(1, (double)decodeSize / Math.Max(width, height));
        return (Math.Max(1, (int)Math.Round(width * factor)), Math.Max(1, (int)Math.Round(height * factor)));
    }

    private static ImageSource Scale(int decodeSize, BitmapSource bmp)
    {
        var factor = (double)decodeSize / Math.Max(bmp.PixelWidth, bmp.PixelHeight);
        BitmapSource scaled = factor < 1 ? new TransformedBitmap(bmp, new ScaleTransform(factor, factor)) : bmp;
        // Bake into a plain pixel bitmap with no source chain: animations clone their key frames on the UI thread,
        // and a clone that walks back to a bitmap created on this (background) thread throws a cross-thread error.
        var stride = scaled.PixelWidth * 4;
        var pixels = new byte[stride * scaled.PixelHeight];
        scaled.CopyPixels(pixels, stride, 0);
        var result = BitmapSource.Create(scaled.PixelWidth, scaled.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }

    private static void FillRect(int[] canvas, int width, int height, int x, int y, int w, int h)
    {
        if (x >= width || y >= height) return; // frame lies outside the canvas; nothing to clear
        for (var row = y; row < Math.Min(y + h, height); row++)
            Array.Clear(canvas, row * width + x, Math.Max(0, Math.Min(w, width - x)));
    }

    private static T? Query<T>(BitmapMetadata? meta, string query)
    {
        try
        {
            return meta?.GetQuery(query) is T value ? value : default;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or InvalidOperationException)
        {
            return default;
        }
    }
}
