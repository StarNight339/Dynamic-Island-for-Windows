using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Core;
using DynamicIsland.Core.Settings;

namespace DynamicIsland;

/// <summary>
/// Sidebar of settings pages. Each page renders its sections' <see cref="SettingItem"/>s: one section as plain rows,
/// several as groups under their own headers (on the Activities page folded to the header and its main switch).
/// Rows marked advanced only show with "Show advanced" on.
/// </summary>
public partial class SettingsWindow : Window
{
    private static int _lastPage;

    /// <summary>Groups the user unfolded, kept while the app runs.</summary>
    private static readonly HashSet<string> Unfolded = [];

    private readonly SettingsStore _store;
    private List<SettingItem> _items = [];
    private bool _loading;

    public SettingsWindow(SettingsRegistry registry, SettingsStore store)
    {
        InitializeComponent();
        _store = store;
        _loading = true;
        AdvancedToggle.IsChecked = store.Get<GeneralSettings>().ShowAdvanced;
        _loading = false;
        Nav.ItemsSource = registry.Pages;
        Nav.SelectedIndex = Math.Clamp(_lastPage, 0, registry.Pages.Count - 1);

        // A setting may change elsewhere (island, tray) while this page is open.
        _store.Changed += OnStoreChanged;
        Closed += (_, _) => _store.Changed -= OnStoreChanged;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (NativeMethods.ApplyDarkMica(hwnd))
        {
            Background = Brushes.Transparent;
            HwndSource.FromHwnd(hwnd)!.CompositionTarget.BackgroundColor = Colors.Transparent;
        }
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
        if (Nav.SelectedItem is not SettingsPage) return;
        _lastPage = Nav.SelectedIndex;
        BuildPage(animate: true);
    }

    private void BuildPage(bool animate)
    {
        if (Nav.SelectedItem is not SettingsPage page) return;
        PageTitle.Text = page.Title;
        Page.Children.Clear();
        _items = [];

        var groups = new List<(ISettingsSection Section, List<SettingItem> Visible)>();
        foreach (var section in page.Sections)
        {
            var items = section.Build().ToList();
            _items.AddRange(items);
            var visible = items.Where(i => ShowAdvanced || !i.IsAdvanced).ToList();
            if (visible.Count > 0) groups.Add((section, visible)); // e.g. the local API is all advanced
        }

        // A lone group (General without the advanced API) needs no heading repeating the page title.
        if (groups.Count == 1 && !page.Collapsible)
            foreach (var item in groups[0].Visible) Page.Children.Add(CreateCard(item));
        else
            foreach (var (section, visible) in groups) Page.Children.Add(CreateGroup(section, visible, page.Collapsible));
        if (animate) AnimatePageIn();
    }

    /// <summary>
    /// A section on a multi-section page: a header (icon, title and, if it has one, its main switch) over its rows.
    /// On a collapsible page the rows fold away behind a chevron, so the page reads as a short list of switches.
    /// </summary>
    private FrameworkElement CreateGroup(ISettingsSection section, List<SettingItem> visible, bool collapsible)
    {
        var primary = visible.OfType<ToggleItem>().FirstOrDefault(t => t.IsPrimary);
        var rest = visible.Where(i => !ReferenceEquals(i, primary)).ToList();
        var group = new StackPanel { Margin = new Thickness(0, 0, 0, collapsible ? 4 : 18) };

        if (!collapsible)
        {
            group.Children.Add(new TextBlock
            {
                Text = section.Title,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(2, 0, 0, 8),
            });
            if (primary is not null) group.Children.Add(CreateCard(primary));
            foreach (var item in rest) group.Children.Add(CreateCard(item));
            return group;
        }

        var body = new StackPanel { Margin = new Thickness(28, 4, 0, 6) };
        foreach (var item in rest) body.Children.Add(CreateCard(item));
        var open = Unfolded.Contains(section.Title);
        body.Visibility = open && rest.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var icon = new TextBlock { Text = section.Icon, FontSize = 18, Width = 28, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(StyleProperty, "Icon");
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = section.Title, FontSize = 14 });
        if (primary?.Description is { Length: > 0 } description)
        {
            titles.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.FindResource("TextSecondary"),
            });
        }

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
            FontSize = 12,
            Margin = new Thickness(16, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.FindResource("TextSecondary"),
            Visibility = rest.Count > 0 ? Visibility.Visible : Visibility.Hidden,
        };
        chevron.SetResourceReference(StyleProperty, "Icon");
        right.Children.Add(chevron);

        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(icon);
        row.Children.Add(right);
        row.Children.Add(titles);
        var header = Card(row);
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

        group.Children.Add(header);
        group.Children.Add(body);
        return group;
    }

    private static bool IsInside<T>(DependencyObject d) where T : DependencyObject
    {
        for (var e = d; e is not null; e = e is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
            if (e is T) return true;
        return false;
    }

    private static Border CreateCard(SettingItem item)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = item.Label, FontSize = 14 });
        if (!string.IsNullOrEmpty(item.Description))
        {
            text.Children.Add(new TextBlock
            {
                Text = item.Description,
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.FindResource("TextSecondary"),
            });
        }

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
        return Card(grid);
    }

    private static Border Card(UIElement child) => new()
    {
        Child = child,
        MinHeight = 64,
        Padding = new Thickness(18, 12, 18, 12),
        Margin = new Thickness(0, 0, 0, 4),
        CornerRadius = new CornerRadius(8),
        Background = new SolidColorBrush(Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
        BorderThickness = new Thickness(1),
    };

    private void AnimatePageIn()
    {
        var duration = TimeSpan.FromMilliseconds(220);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        PageShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, duration) { EasingFunction = ease });
    }
}
