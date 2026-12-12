using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Core;
using DynamicIsland.Core.Settings;

namespace DynamicIsland;

/// <summary>
/// Sidebar of settings pages, each with a coloured icon tile. A page renders its sections' <see cref="SettingItem"/>s
/// as cards of rows under small caps captions (the section's title, or the rows' <see cref="SettingItem.Group"/>).
/// On the Activities page each section is one card, folded to its header and main switch. Rows marked advanced
/// only show with "Show advanced" on.
/// </summary>
public partial class SettingsWindow : Window
{
    private static int _lastPage;

    /// <summary>Groups the user unfolded, kept while the app runs.</summary>
    private static readonly HashSet<string> Unfolded = [];

    // Tile colours: the pages' (Panels.dc.html) and, on the Activities page, each activity's own accent.
    private static readonly Color TileGrey = Color.FromRgb(0x63, 0x63, 0x66);

    private static readonly Dictionary<string, string> PageTiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Appearance"] = "AccentMediaDefault",
        ["Activities"] = "AccentOrange",
        ["About"] = "AccentInfo",
    };

    private static readonly Dictionary<string, string> SectionTiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Media"] = "AccentMediaDefault",
        ["Timer"] = "AccentTimer",
        ["Claude Code"] = "AccentClaude",
        ["File shelf"] = "AccentShelf",
        ["Downloads"] = "AccentProgress",
        ["Battery"] = "AccentGreen",
        ["Volume"] = "AccentInfo",
    };

    private static readonly Brush CardBackground = Frozen(Color.FromRgb(0x1C, 0x1C, 0x1F));
    private static readonly Brush SeparatorBrush = Frozen(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));

    private readonly SettingsStore _store;
    private List<SettingItem> _items = [];
    private bool _loading;

    /// <summary>A sidebar entry: the page plus its tile.</summary>
    private sealed record NavEntry(SettingsPage Page, Brush Tile, Brush Glyph)
    {
        public string Title => Page.Title;
        public string Icon => Page.Icon;
    }

    public SettingsWindow(SettingsRegistry registry, SettingsStore store)
    {
        InitializeComponent();
        _store = store;
        _loading = true;
        AdvancedToggle.IsChecked = store.Get<GeneralSettings>().ShowAdvanced;
        _loading = false;
        Nav.ItemsSource = registry.Pages.Select(p =>
        {
            var tile = TileColour(PageTiles, p.Title);
            return new NavEntry(p, Frozen(tile), GlyphBrush(tile));
        }).ToList();
        Nav.SelectedIndex = Math.Clamp(_lastPage, 0, registry.Pages.Count - 1);

        // A setting may change elsewhere (island, tray) while this page is open.
        _store.Changed += OnStoreChanged;
        Closed += (_, _) => _store.Changed -= OnStoreChanged;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Dark title bar. The window paints its own solid surfaces, so a Mica backdrop (if any) stays hidden.
        NativeMethods.ApplyDarkMica(new WindowInteropHelper(this).Handle);
    }

    private void OnStoreChanged(string _)
    {
        foreach (var item in _items) item.Refresh();
    }

    private bool ShowAdvanced => AdvancedToggle.IsChecked == true;

    private void Advanced_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _store.Get<GeneralSettings>().ShowAdvanced = ShowAdvanced;
        _store.Save<GeneralSettings>();
        BuildPage(animate: false);
    }

    private void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not NavEntry) return;
        _lastPage = Nav.SelectedIndex;
        BuildPage(animate: true);
    }

    private void BuildPage(bool animate)
    {
        if (Nav.SelectedItem is not NavEntry { Page: var page }) return;
        PageTitle.Text = page.Title;
        Page.Children.Clear();
        _items = [];

        foreach (var section in page.Sections)
        {
            var items = section.Build().ToList();
            _items.AddRange(items);
            var visible = items.Where(i => ShowAdvanced || !i.IsAdvanced).ToList();
            if (visible.Count == 0) continue; // e.g. the local API is all advanced

            if (page.Collapsible)
            {
                Page.Children.Add(CreateFoldingCard(section, visible));
                continue;
            }

            // Consecutive rows of the same group share a card; a preview stands on its own above them.
            var i = 0;
            while (i < visible.Count)
            {
                if (visible[i].Standalone)
                {
                    var preview = visible[i++].CreateEditor();
                    Page.Children.Add(preview);
                    continue;
                }
                var caption = visible[i].Group ?? section.Title;
                var rows = new List<SettingItem>();
                while (i < visible.Count && !visible[i].Standalone && (visible[i].Group ?? section.Title) == caption)
                    rows.Add(visible[i++]);
                // A caption repeating the page title (General, About) says nothing.
                Page.Children.Add(CreateGroup(string.Equals(caption, page.Title, StringComparison.OrdinalIgnoreCase) ? null : caption, rows));
            }
        }
        if (animate) AnimatePageIn();
    }

    /// <summary>An uppercase caption over a card of rows, separated by hairlines.</summary>
    private static FrameworkElement CreateGroup(string? caption, List<SettingItem> rows)
    {
        var group = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        if (caption is not null)
        {
            var text = new TextBlock { Text = caption.ToUpperInvariant(), Opacity = 0.55, Margin = new Thickness(18, 0, 0, 8) };
            text.SetResourceReference(StyleProperty, "Text.Caption");
            group.Children.Add(text);
        }

        var list = new StackPanel();
        foreach (var item in rows)
        {
            if (list.Children.Count > 0) list.Children.Add(Separator());
            list.Children.Add(CreateRow(item));
        }
        group.Children.Add(Card(list));
        return group;
    }

    /// <summary>
    /// A section on the Activities page: one card whose header (tile, title, description, main switch, chevron)
    /// folds the rest of its rows away, so the page reads as a short list of switches.
    /// </summary>
    private FrameworkElement CreateFoldingCard(ISettingsSection section, List<SettingItem> visible)
    {
        var primary = visible.OfType<ToggleItem>().FirstOrDefault(t => t.IsPrimary);
        var rest = visible.Where(i => !ReferenceEquals(i, primary)).ToList();

        var body = new StackPanel();
        foreach (var item in rest)
        {
            body.Children.Add(Separator());
            body.Children.Add(CreateRow(item));
        }
        var open = Unfolded.Contains(section.Title);
        body.Visibility = open && rest.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var tileColour = TileColour(SectionTiles, section.Title);
        var glyph = new TextBlock { Text = section.Icon, HorizontalAlignment = HorizontalAlignment.Center, Foreground = GlyphBrush(tileColour) };
        glyph.SetResourceReference(StyleProperty, "Icon");
        glyph.SetResourceReference(TextBlock.FontSizeProperty, "FontBody");
        var tile = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 0, 14, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Frozen(tileColour),
            Child = glyph,
        };
        var titles = Titles(section.Title, primary?.Description);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (primary is not null)
        {
            var editor = primary.CreateEditor();
            editor.Margin = new Thickness(24, 0, 0, 0);
            right.Children.Add(editor);
        }
        var chevron = new TextBlock
        {
            Text = open ? "" : "", // up / down
            Margin = new Thickness(16, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = rest.Count > 0 ? Visibility.Visible : Visibility.Hidden,
        };
        chevron.SetResourceReference(StyleProperty, "Icon");
        chevron.SetResourceReference(TextBlock.FontSizeProperty, "FontCaption");
        chevron.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        right.Children.Add(chevron);

        var row = new DockPanel();
        DockPanel.SetDock(tile, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(tile);
        row.Children.Add(right);
        row.Children.Add(titles);
        var header = Row(row);
        if (rest.Count > 0)
        {
            header.Cursor = Cursors.Hand;
            // The switch handles its own clicks; anywhere else on the header folds / unfolds the group.
            header.MouseLeftButtonUp += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject d && IsInside<CheckBox>(d)) return;
                var nowOpen = body.Visibility != Visibility.Visible;
                body.Visibility = nowOpen ? Visibility.Visible : Visibility.Collapsed;
                chevron.Text = nowOpen ? "" : "";
                if (nowOpen) Unfolded.Add(section.Title);
                else Unfolded.Remove(section.Title);
            };
        }

        var card = Card(new StackPanel { Children = { header, body } });
        card.Margin = new Thickness(0, 0, 0, 12);
        return card;
    }

    private static bool IsInside<T>(DependencyObject d) where T : DependencyObject
    {
        for (var e = d; e is not null; e = e is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (e is T) return true;
        return false;
    }

    /// <summary>A label (and description) with the item's editor on the right, or below it for wide editors.</summary>
    private static Border CreateRow(SettingItem item)
    {
        var text = Titles(item.Label, item.Description);
        var editor = item.CreateEditor();
        var grid = new Grid
        {
            VerticalAlignment = VerticalAlignment.Center,
            ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } },
            RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } },
        };
        grid.Children.Add(text);
        if (item.WideEditor)
        {
            editor.Margin = new Thickness(0, 12, 0, 0);
            Grid.SetRow(editor, 1);
            Grid.SetColumnSpan(editor, 2);
        }
        else
        {
            editor.Margin = new Thickness(24, 0, 0, 0);
            Grid.SetColumn(editor, 1);
        }
        grid.Children.Add(editor);

        var row = Row(grid);
        // Greyed out (and inert) while its condition is off, e.g. colour strength without activity colours.
        row.SetBinding(IsEnabledProperty, new Binding(nameof(SettingItem.IsEnabled)) { Source = item, Mode = BindingMode.OneWay });
        return row;
    }

    private static StackPanel Titles(string title, string? description)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = title };
        label.SetResourceReference(StyleProperty, "Text.BodyStrong");
        text.Children.Add(label);
        if (!string.IsNullOrEmpty(description))
        {
            var line = new TextBlock { Text = description, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            line.SetResourceReference(StyleProperty, "Text.Body");
            line.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            text.Children.Add(line);
        }
        return text;
    }

    private static readonly Style RowStyle = CreateRowStyle();

    private static Style CreateRowStyle()
    {
        var style = new Style(typeof(Border));
        style.Triggers.Add(new Trigger { Property = IsEnabledProperty, Value = false, Setters = { new Setter(OpacityProperty, 0.45) } });
        style.Seal();
        return style;
    }

    private static Border Row(UIElement child) => new()
    {
        Child = child,
        MinHeight = 44,
        Padding = new Thickness(18, 14, 18, 14),
        Background = Brushes.Transparent, // the whole row is hit-testable (folding headers)
        Style = RowStyle,
    };

    private static Border Separator() => new() { Height = 1, Margin = new Thickness(18, 0, 0, 0), Background = SeparatorBrush };

    private static Border Card(UIElement child)
    {
        var card = new Border { Child = child, Background = CardBackground };
        card.SetResourceReference(Border.CornerRadiusProperty, "RadiusL");
        return card;
    }

    private static Color TileColour(Dictionary<string, string> tiles, string title) =>
        tiles.TryGetValue(title, out var key) && Application.Current?.TryFindResource(key) is SolidColorBrush b ? b.Color : TileGrey;

    /// <summary>White glyphs, or dark ones on a light tile (the shelf's yellow).</summary>
    private static Brush GlyphBrush(Color tile) => ThemeManager.Luminance(tile) > 0.6 ? Frozen(Color.FromRgb(0x1C, 0x1C, 0x1E)) : Brushes.White;

    private static SolidColorBrush Frozen(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    private void AnimatePageIn()
    {
        var duration = TimeSpan.FromMilliseconds(220);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        PageShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, duration) { EasingFunction = ease });
    }
}
