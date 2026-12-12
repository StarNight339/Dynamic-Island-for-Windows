using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace DynamicIsland;

public partial class IslandWindow
{
    /// <summary>A different activity's content arrives: it fades and pops in (the old one morphs out over it).</summary>
    private void FadeInContent(double scaleFrom, MorphSnapshot? ghost)
    {
        // All on springs in the same loop as the capsule, so every part moves at the display's full frame rate
        // (WPF animations stop at 60 fps) and in step with each other. New content always starts unseen.
        _fade.Reset(0);
        _fade.Target = 1;

        // Pops in with the island's own spring. If a pop is already under way, keep its momentum instead of
        // jumping back to the start.
        if (_pop.IsSettled) _pop.Reset(scaleFrom);
        _pop.Target = 1;

        if (ghost is { } g) Morph(g);
    }

    // ---- Morphing ----------------------------------------------------------------------------------------------

    private readonly record struct MorphSnapshot(ImageSource Image, double Width, double Height);

    /// <summary>A still of the outgoing content, so it can melt into the new one.</summary>
    private MorphSnapshot? Snapshot()
    {
        var width = Host.ActualWidth;
        var height = Host.ActualHeight;
        if (_hidden || width < 1 || height < 1 || PresentationSource.FromVisual(Host) is null) return null;

        var dpi = VisualTreeHelper.GetDpi(this);
        var sx = dpi.DpiScaleX * _scale;
        var sy = dpi.DpiScaleY * _scale;
        // Draw through a VisualBrush: RenderTargetBitmap would otherwise include Host's offset in the window.
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
        {
            dc.DrawRectangle(new VisualBrush(Host)
            {
                Viewbox = new Rect(0, 0, width, height),
                ViewboxUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.Fill,
            }, null, new Rect(0, 0, width, height));
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * sx), (int)Math.Ceiling(height * sy),
            96 * sx, 96 * sy, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        bitmap.Freeze();
        return new MorphSnapshot(bitmap, width, height);
    }

    /// <summary>The old content blurs, shrinks and fades while the new one comes into focus (see <see cref="ApplyMorph"/>).</summary>
    private void Morph(MorphSnapshot ghost)
    {
        Ghost.Source = ghost.Image;
        Ghost.Width = ghost.Width;
        Ghost.Height = ghost.Height;
        Ghost.Visibility = Visibility.Visible;
        Ghost.Effect = _ghostBlur;
        HostInner.Effect = _contentBlur;
        _morph.Reset(0);
        _morph.Target = 1;
    }

    private readonly BlurEffect _ghostBlur = new() { RenderingBias = RenderingBias.Performance };
    private readonly BlurEffect _contentBlur = new() { RenderingBias = RenderingBias.Performance };

    private void ApplyMorph()
    {
        if (Ghost.Visibility != Visibility.Visible && HostInner.Effect is null) return;
        var m = Math.Clamp(_morph.Value, 0, 1);
        Ghost.Opacity = 1 - m;
        GhostScale.ScaleX = GhostScale.ScaleY = 1 - 0.08 * m;
        _ghostBlur.Radius = 10 * m;
        _contentBlur.Radius = 10 * (1 - m);
        if (!_morph.IsSettled) return;

        // An effect makes WPF render the content through a shader every frame; drop it as soon as it's sharp.
        Ghost.Visibility = Visibility.Collapsed;
        Ghost.Source = null;
        Ghost.Effect = null;
        HostInner.Effect = null;
    }
}
