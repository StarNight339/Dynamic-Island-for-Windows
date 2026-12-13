using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Core;

namespace DynamicIsland.Views;

/// <summary>Fills a round icon badge with exactly one of: Fluent glyph, colour emoji, or an image.</summary>
internal static class BadgeFill
{
    /// <summary>The picture a badge's image brush shows, so refilling with the same one keeps the brush.</summary>
    private static readonly DependencyProperty ShownImageProperty = DependencyProperty.RegisterAttached(
        "ShownImage", typeof(NotifyImage), typeof(BadgeFill));

    /// <param name="icon">A Segoe Fluent Icons glyph (private-use char) or any text/emoji, shown in colour.</param>
    /// <param name="image">When set, replaces <paramref name="icon"/> with a rounded image (animated GIFs loop).</param>
    /// <param name="imageRadius">Corner radius of the app-icon style square used for images.</param>
    public static void Apply(Border badge, TextBlock glyph, Emoji.Wpf.TextBlock emoji, string icon, Brush accent,
        NotifyImage? image, double imageRadius)
    {
        if (image is not null)
        {
            // App-icon style: rounded square filled by the image, no accent circle behind it.
            glyph.Visibility = emoji.Visibility = Visibility.Collapsed;
            badge.CornerRadius = new CornerRadius(imageRadius);
            // Badges are refilled on every progress update: keep the brush (and a GIF's running animation) while
            // the picture is the same, or it would jump back to its first frame each time.
            if (ReferenceEquals(badge.GetValue(ShownImageProperty), image) && badge.Background is ImageBrush) return;
            var brush = new ImageBrush(image.Still) { Stretch = Stretch.UniformToFill };
            if (image.IsAnimated) brush.BeginAnimation(ImageBrush.ImageSourceProperty, FrameAnimation(image));
            badge.Background = brush;
            badge.SetValue(ShownImageProperty, image);
            return;
        }

        badge.ClearValue(ShownImageProperty);
        badge.CornerRadius = new CornerRadius(badge.Width / 2);
        badge.Background = accent;
        var isGlyph = IsFluentGlyph(icon);
        glyph.Visibility = isGlyph ? Visibility.Visible : Visibility.Collapsed;
        emoji.Visibility = isGlyph ? Visibility.Collapsed : Visibility.Visible;
        // Emoji / plain text: drawn in colour by Emoji.Wpf.
        if (isGlyph) glyph.Text = icon;
        else emoji.Text = icon;
    }

    /// <summary>Steps through the GIF frames with their own delays, looping forever (a badge brush or a hero image).</summary>
    internal static ObjectAnimationUsingKeyFrames FrameAnimation(NotifyImage image)
    {
        var anim = new ObjectAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        var at = TimeSpan.Zero;
        for (var i = 0; i < image.Frames!.Length; i++)
        {
            anim.KeyFrames.Add(new DiscreteObjectKeyFrame(image.Frames[i], KeyTime.FromTimeSpan(at)));
            at += image.Delays![i];
        }
        anim.Duration = at;
        anim.Freeze(); // frozen timelines aren't cloned when the clock starts
        return anim;
    }

    /// <summary>Fluent/MDL2 icons live in the Unicode private-use area.</summary>
    internal static bool IsFluentGlyph(string s) => s.Length == 1 && s[0] is >= '' and <= '';
}
