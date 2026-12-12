using System.Windows;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland.Views;

/// <summary>Shared value / colour properties of <see cref="ApiBar"/> and <see cref="ProgressRing"/>.</summary>
public abstract class ApiProgressShape : FrameworkElement
{
    private static readonly Brush DefaultTrack = ApiItem.Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(ApiProgressShape),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, null,
            (_, v) => Math.Clamp(v is double d && !double.IsNaN(d) ? d : 0, 0, 1)));

    /// <summary>0..1.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
        nameof(Foreground), typeof(Brush), typeof(ApiProgressShape),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(ApiProgressShape),
        new FrameworkPropertyMetadata(DefaultTrack, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The unfilled part; follows the theme's <c>Track</c> brush.</summary>
    public Brush Track
    {
        get => (Brush)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    protected ApiProgressShape() => SetResourceReference(TrackProperty, "Track");
}

/// <summary>A rounded progress bar as tall as the element (5 compact, 6 open).</summary>
public sealed class ApiBar : ApiProgressShape
{
    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var r = h / 2;
        dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, w, h), r, r);
        if (Value > 0) dc.DrawRoundedRectangle(Foreground, null, new Rect(0, 0, Math.Max(h, w * Value), h), r, r);
    }
}

/// <summary>A progress ring (26 in the compact notch): a track circle and an arc from 12 o'clock, clockwise.</summary>
public sealed class ProgressRing : ApiProgressShape
{
    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(ProgressRing),
        new FrameworkPropertyMetadata(3.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        var t = StrokeThickness;
        var radius = (size - t) / 2;
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(Track, t), centre, radius, radius);
        if (Value <= 0) return;

        var pen = new Pen(Foreground, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (Value >= 1)
        {
            dc.DrawEllipse(null, pen, centre, radius, radius);
            return;
        }
        var angle = Value * 2 * Math.PI;
        var start = new Point(centre.X, centre.Y - radius);
        var end = new Point(centre.X + radius * Math.Sin(angle), centre.Y - radius * Math.Cos(angle));
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(start, false, false);
            g.ArcTo(end, new Size(radius, radius), 0, Value > 0.5, SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }
}

