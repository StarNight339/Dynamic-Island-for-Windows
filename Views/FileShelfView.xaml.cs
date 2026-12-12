using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Core;

namespace DynamicIsland.Views;

/// <summary>
/// The file shelf. Raises events for every action; <see cref="Providers.FileShelfProvider"/> does the work.
/// Tiles can be double-clicked to open, or dragged out into other apps.
/// </summary>
public partial class FileShelfView : IslandView
{
    // Three tiles across the large (520) island: 3 × 152 + 2 × 10 = 520 − PadExpanded.
    private const double TileWidth = 152, TileHeight = 92, TileGap = 10;

    private readonly Dictionary<string, ImageSource?> _icons = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private IReadOnlyList<string> _items = [];
    private bool _dropHint;
    private Point? _pressAt;

    public event Action<string[]>? CopyRequested;
    public event Action<string[]>? CopyPathRequested;
    public event Action<string>? OpenRequested;
    public event Action<string>? RevealRequested;
    public event Action<string>? RemoveRequested;
    public event Action? ClearRequested;

    /// <summary>A drag out of the shelf ended (dropped somewhere or cancelled).</summary>
    public event Action? DragOutFinished;

    public override Size CompactSize => new(CompactWidth, CompactHeight);

    // PadExpanded 16 + header 28 + 14 + tiles 92 + 20.
    public override Size ExpandedSize => new(LargeWidth, 170);

    public override Color? Accent => ThemeColour("AccentShelf");
    public override BubbleInfo Bubble => new("\uE8A5", (Brush)FindResource("AccentShelf"));
    protected override FrameworkElement CompactPart => CompactRoot;
    protected override FrameworkElement ExpandedPart => ExpandedRoot;

    public FileShelfView()
    {
        InitializeComponent();
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            StatusText.Text = CountLabel(_items.Count);
            StatusText.Foreground = (Brush)FindResource("TextSecondary");
        };
        Populate([]);
    }

    /// <summary>Rebuilds the tiles from the shelf's paths (newest first).</summary>
    public void Populate(IReadOnlyList<string> items)
    {
        _items = items;
        foreach (var stale in _icons.Keys.Where(k => !items.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList())
            _icons.Remove(stale);

        Tiles.Children.Clear();
        foreach (var path in items) Tiles.Children.Add(CreateTile(path));

        CompactCount.Text = items.Count == 0 ? "The shelf is empty" : CountLabel(items.Count) + " on the shelf";
        CompactBadge.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CompactBadgeText.Text = items.Count > 99 ? "99+" : items.Count.ToString();
        if (!_statusTimer.IsEnabled) StatusText.Text = CountLabel(items.Count);
        HeaderActions.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateDropZone();
    }

    /// <summary>Shows the dashed drop zone over the tiles while files are being dragged in.</summary>
    public void ShowDropHint(bool on)
    {
        _dropHint = on;
        UpdateDropZone();
    }

    /// <summary>Briefly replaces the file count in the header with a message ("Copied", "Added 3 files").</summary>
    public void Flash(string message, Brush? brush = null)
    {
        StatusText.Text = message;
        StatusText.Foreground = brush ?? (Brush)FindResource("AccentGreen");
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void UpdateDropZone()
    {
        var show = _dropHint || _items.Count == 0;
        DropZone.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        // Over the tiles while dragging in: an opaque veil so the hint reads; on an empty shelf just a faint tile.
        var baseColor = (TryFindResource("SurfaceBase") as SolidColorBrush)?.Color ?? Color.FromRgb(0x1C, 0x1C, 0x1E);
        DropZone.Background = new SolidColorBrush(Color.FromArgb((byte)(_items.Count == 0 && !_dropHint ? 0x14 : 0xD8), baseColor.R, baseColor.G, baseColor.B));
        DropZoneText.Text = _dropHint ? "Drop to add to the shelf" : "Drop files here";
    }

    private static string CountLabel(int count) => count == 1 ? "1 file" : $"{count} files";

    private static string DisplayName(string path)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrEmpty(name) ? path : name; // drive roots have no file name
    }

    /// <summary>"19.3 MB", "412 KB", "3 KB"; folders say so.</summary>
    internal static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{Math.Max(1, Math.Round(bytes / 1024.0)):0} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.#} GB",
    };

    private static string SizeLabel(string path)
    {
        try
        {
            if (Directory.Exists(path)) return "Folder";
            var file = new FileInfo(path);
            return file.Exists ? FormatSize(file.Length) : "Missing";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "";
        }
    }

    /// <summary>A tile on a soft wash of the shelf colour: icon, name, size; the actions appear top-right on hover.</summary>
    private FrameworkElement CreateTile(string path)
    {
        if (!_icons.TryGetValue(path, out var icon)) _icons[path] = icon = FileActions.GetIcon(path);

        FrameworkElement picture = icon is null
            ? Glyph(Directory.Exists(path) ? "\uE8B7" : "\uE8A5", 26)
            : new Image { Source = icon, Stretch = Stretch.Uniform, Width = 28, Height = 28 };
        picture.HorizontalAlignment = HorizontalAlignment.Left;
        picture.VerticalAlignment = VerticalAlignment.Top;
        if (icon is null) picture.SetResourceReference(TextBlock.ForegroundProperty, "AccentActive");
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);

        var name = new TextBlock { Text = DisplayName(path), TextWrapping = TextWrapping.NoWrap, Margin = new Thickness(0, 8, 0, 0) };
        name.SetResourceReference(StyleProperty, "Text.BodyStrong");
        var size = new TextBlock { Text = SizeLabel(path) };
        size.SetResourceReference(TextBlock.FontSizeProperty, "FontCaption");
        size.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Opacity = 0,
            Margin = new Thickness(0, -4, -4, 0),
            Children =
            {
                ActionButton("\uE8C8", "Copy file", () => CopyRequested?.Invoke([path])),
                ActionButton("\uE71B", "Copy path", () => CopyPathRequested?.Invoke([path])),
                ActionButton("\uE838", "Show in folder", () => RevealRequested?.Invoke(path)),
                ActionButton("\uE711", "Remove from shelf", () => RemoveRequested?.Invoke(path)),
            },
        };

        var layout = new Grid
        {
            Children = { new StackPanel { Children = { picture, name, size } }, actions },
        };

        var tile = new Border
        {
            Width = TileWidth,
            Height = TileHeight,
            Margin = new Thickness(0, 0, TileGap, 0),
            Padding = new Thickness(12),
            Cursor = Cursors.Hand,
            ToolTip = path,
            Child = layout,
        };
        tile.SetResourceReference(Border.CornerRadiusProperty, "RadiusM");
        tile.SetResourceReference(Border.BackgroundProperty, "AccentActiveSoft");
        ToolTipService.SetInitialShowDelay(tile, 700);

        tile.MouseEnter += (_, _) =>
        {
            tile.SetResourceReference(Border.BackgroundProperty, "SurfaceHover");
            actions.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        };
        tile.MouseLeave += (_, _) =>
        {
            tile.SetResourceReference(Border.BackgroundProperty, "AccentActiveSoft");
            actions.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)));
            _pressAt = null;
        };
        // Buttons mark their own presses handled, so these only see presses on the tile itself.
        tile.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2)
            {
                _pressAt = null;
                OpenRequested?.Invoke(path);
                return;
            }
            _pressAt = e.GetPosition(tile);
        };
        tile.MouseLeftButtonUp += (_, _) => _pressAt = null;
        tile.MouseMove += (_, e) =>
        {
            if (_pressAt is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
            var delta = e.GetPosition(tile) - start;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            _pressAt = null;
            if (!FileShelf.Exists(path))
            {
                Flash("File is gone", (Brush)FindResource("AccentRed"));
                return;
            }
            DragDrop.DoDragDrop(tile, FileActions.CreateDragData([path]), DragDropEffects.Copy | DragDropEffects.Link);
            tile.SetResourceReference(Border.BackgroundProperty, "AccentActiveSoft");
            actions.Opacity = 0;
            DragOutFinished?.Invoke();
        };
        return tile;
    }

    private static TextBlock Glyph(string glyph, double size)
    {
        var text = new TextBlock { Text = glyph, FontSize = size };
        text.SetResourceReference(StyleProperty, "Icon");
        return text;
    }

    private static Button ActionButton(string glyph, string tip, Action run)
    {
        var button = new Button { Content = glyph, ToolTip = tip, Width = 22, Height = 22, FontSize = 11 };
        button.SetResourceReference(StyleProperty, "IslandButton");
        button.Click += (_, e) =>
        {
            e.Handled = true;
            run();
        };
        return button;
    }

    private void Scroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        Scroller.ScrollToHorizontalOffset(Scroller.HorizontalOffset - e.Delta / 2.0);
        e.Handled = true;
    }

    private void CopyAll_Click(object sender, RoutedEventArgs e) => CopyRequested?.Invoke(_items.ToArray());
    private void CopyAllPaths_Click(object sender, RoutedEventArgs e) => CopyPathRequested?.Invoke(_items.ToArray());
    private void Clear_Click(object sender, RoutedEventArgs e) => ClearRequested?.Invoke();
}
