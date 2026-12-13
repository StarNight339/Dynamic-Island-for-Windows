using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Core;
using DynamicIsland.Core.Settings;
using DynamicIsland.Views;
using Microsoft.Win32;

namespace DynamicIsland;

public partial class IslandWindow : Window
{
    /// <summary>
    /// The window at scale 1. It holds the largest island with room to spare: the large layout (520 × up to 320)
    /// stretched by squash &amp; stretch, the open notch's ears on both sides, the floating gap above and the split-off
    /// bubble beside it, plus spring overshoot. Transparent pixels are click-through, so the spare room costs nothing.
    /// </summary>
    internal const double BaseWidth = 600;
    internal const double BaseHeight = 360;

    /// <summary>Space between the capsule and the split-off bubble.</summary>
    internal const double BubbleGap = 8;

    private double _expandedRadius = 28;
    private double _scale = 1;

    private readonly ActivityManager _activities;
    private readonly SettingsStore _settings;
    private readonly ClockView _idleView;
    private readonly DispatcherTimer _hoverDelay = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly DispatcherTimer _leaveDelay = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly DispatcherTimer _housekeeping = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _dragWatch = new() { Interval = TimeSpan.FromMilliseconds(250) };

    // Every moving part of the island is a spring on one render-loop hook, which only runs while something moves.
    private readonly Spring _width, _height, _radius; // the capsule
    private readonly Spring _pop;                      // content scale when it changes
    private readonly Spring _fade;                     // content opacity when it changes, 0..1
    private readonly Spring _blend;                    // content: compact (0) ↔ expanded (1) layout, lags the container
    private readonly Spring _morph;                    // old content → new content, 0..1
    private readonly Spring _split;                    // 0 = bubble merged into the capsule, 1 = split off
    private readonly Spring _tiltX, _tiltY;            // pointer over the open island, -1..1
    private readonly Spring _tuck;                     // 0 = shown, 1 = shrunk into a dot and popped (hidden)
    private readonly Spring _attach;                   // 0 = floating capsule, 1 = notch hanging from the screen edge
    private readonly Spring _washOn;                   // accent wash: 0 = none, 1 = full (× strength)
    private readonly Spring _washMix;                  // accent wash: old colour (0) → new colour (1)
    private readonly SpringLoop _loop;

    private IslandView? _shown;
    private IslandView? _bubbleView;
    private double _bubbleSize = 36;
    private bool _hover;

    /// <summary>The pointer opened the island from the bubble, so it shows the runner-up activity.</summary>
    private bool _bubbleHover;

    private const int HideHotkeyId = 0x4449; // "DI"
    private const uint VK_H = 0x48;

    private bool _fullscreen;
    private bool _hidden;
    private bool _hotkeyRegistered;
    private IntPtr _hwnd;

    /// <summary>Right-click on the island.</summary>
    public event Action? QuickPanelRequested;

    /// <summary>The pointer left the island (after the leave delay).</summary>
    public event Action? HoverEnded;

    /// <summary>Files from another app are being dragged over the island.</summary>
    public event Action? FileDragEntered;

    /// <summary>Files from another app were dropped on the island.</summary>
    public event Action<string[]>? FilesDropped;

    /// <summary>The island was hidden (true) or shown again (false), by the user or for a fullscreen app.</summary>
    public event Action<bool>? HiddenChanged;

    /// <summary>Whether the user hid the island (tray, quick panel, hotkey, API). Important notifications still show.</summary>
    public bool UserHidden
    {
        get => _settings.Get<GeneralSettings>().Hidden;
        set
        {
            var general = _settings.Get<GeneralSettings>();
            if (general.Hidden == value) return;
            general.Hidden = value;
            _settings.Save<GeneralSettings>(); // Changed → UpdateVisibility
        }
    }

    public void ToggleHidden() => UserHidden = !UserHidden;

    /// <summary>Whether the island takes dropped files (the file shelf is on).</summary>
    public bool AcceptsFiles { get; set; }

    public IslandState State { get; private set; } = IslandState.Idle;

    private MotionSettings Motion => _settings.Get<MotionSettings>();

    public IslandWindow(ActivityManager activities, ClockView idleView, SettingsStore settings)
    {
        InitializeComponent();
        _activities = activities;
        _settings = settings;
        _idleView = idleView;

        var initial = idleView.CompactSize;
        _width = new Spring(initial.Width);
        _height = new Spring(initial.Height);
        _radius = new Spring(initial.Height / 2);
        _pop = new Spring(1, tolerance: 0.0005);
        _fade = new Spring(1, tolerance: 0.002);
        _blend = new Spring(0, tolerance: 0.002);
        _morph = new Spring(1, tolerance: 0.002);
        _split = new Spring(0, tolerance: 0.002);
        _tiltX = new Spring(0, tolerance: 0.002);
        _tiltY = new Spring(0, tolerance: 0.002);
        _tuck = new Spring(0, tolerance: 0.002);
        _attach = new Spring(0, tolerance: 0.002);
        _washOn = new Spring(0, tolerance: 0.002);
        _washMix = new Spring(1, tolerance: 0.002);
        _loop = new SpringLoop(OnFrame, _width, _height, _radius, _pop, _fade, _blend, _morph, _split, _tiltX, _tiltY, _tuck,
            _attach, _washOn, _washMix);
        ApplyMotionSettings();

        // The wash and theme overlays move with the capsule (squash + parallax).
        PillTint.RenderTransform = PillTexture.RenderTransform = PillSheen.RenderTransform = PillTransform;
        PillTint.RenderTransformOrigin = PillTexture.RenderTransformOrigin = PillSheen.RenderTransformOrigin = new Point(0.5, 0);
        PillTint.Fill = _washBrush;
        BubbleTint.Fill = _bubbleWashBrush;

        _activities.CurrentChanged += Render;
        _activities.SecondaryChanged += Render;
        _hoverDelay.Tick += (_, _) =>
        {
            _hoverDelay.Stop();
            _hover = true;
            _bubbleHover = Bubble.IsVisible && Bubble.IsMouseOver;
            Render();
        };
        _leaveDelay.Tick += (_, _) =>
        {
            _leaveDelay.Stop();
            _hover = false;
            _bubbleHover = false;
            HoverEnded?.Invoke();
            Render();
        };
        _housekeeping.Tick += (_, _) => Housekeeping();
        _dragWatch.Tick += (_, _) => CheckCursorAfterDrag();

        SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.InvokeAsync(PositionWindow);
        _settings.Changed += id =>
        {
            if (id == MotionSettings.SectionId)
            {
                ApplyMotionSettings();
                Render();
                return;
            }
            if (id != GeneralSettings.SectionId) return;
            UpdateHotkey();
            UpdateVisibility();
        };
        Render();
        OnFrame();
    }

    /// <summary>
    /// Every spring is the island's physics (mass / stiffness / damping from the Motion settings) or derived from it,
    /// so changing the weight or friction changes everything consistently.
    /// </summary>
    private void ApplyMotionSettings()
    {
        var p = SpringParams.FromSettings(Motion);
        // Container: the settings as they are.
        _width.Configure(p);
        _height.Configure(p);
        _radius.Configure(p.WithDampingRatio(Math.Min(1, p.DampingRatio + 0.18))); // corners settle calmer
        _attach.Configure(p.WithDampingRatio(Math.Min(1, p.DampingRatio + 0.18))); // docks like the corners
        // The wash: a calm colour change, never a flash.
        _washOn.Configure(p.WithStiffness(0.8).Critical());
        _washMix.Configure(p.WithStiffness(0.8).Critical());
        _split.Configure(p.WithStiffness(0.8)); // a touch slower, so the pull-apart reads as liquid
        // Content: softer and critically damped, so it follows the container a beat later and never wobbles.
        _blend.Configure(p.WithStiffness(0.7).Critical());
        _fade.Configure(p.WithStiffness(0.9).Critical());
        _morph.Configure(p.WithStiffness(0.8).Critical());
        _pop.Configure(p.WithStiffness(1.3));
        // Pointer smoothing: light and calm whatever the island weighs.
        _tiltX.Configure(new SpringParams(1, 140, 0).WithDampingRatio(0.9));
        _tiltY.Configure(new SpringParams(1, 140, 0).WithDampingRatio(0.9));
    }

    /// <summary>
    /// The container's take-off from rest, as a fraction of its natural frequency: it shoots off toward the new shape
    /// and the damping brakes it softly (see <see cref="Spring.Retarget"/>).
    /// </summary>
    private const double ContainerLaunch = 0.6;

    protected override void OnClosed(EventArgs e)
    {
        if (_hotkeyRegistered) NativeMethods.UnregisterHotKey(_hwnd, HideHotkeyId);
        base.OnClosed(e);
    }

    private void UpdateHotkey()
    {
        if (_hwnd == IntPtr.Zero) return;
        var want = _settings.Get<GeneralSettings>().HideHotkey;
        if (want == _hotkeyRegistered) return;
        if (want)
        {
            // Fails if another app already owns Ctrl+Alt+H; the tray / quick panel / API still work.
            _hotkeyRegistered = NativeMethods.RegisterHotKey(_hwnd, HideHotkeyId,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, VK_H);
        }
        else
        {
            NativeMethods.UnregisterHotKey(_hwnd, HideHotkeyId);
            _hotkeyRegistered = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HideHotkeyId)
        {
            ToggleHidden();
            handled = true;
        }
        return IntPtr.Zero;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.MakeOverlay(_hwnd);
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        UpdateHotkey();
        PositionWindow();
        UpdateVisibility(animate: false); // start hidden straight away if the user left it hidden
        _housekeeping.Start();
    }

    private void PositionWindow()
    {
        var area = SystemParameters.WorkArea; // primary monitor, DIPs; respects a top-docked taskbar
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top;
    }

    /// <summary>Picks the view and target size for the current activity + hover state, then springs there.</summary>
    private void Render()
    {
        var motion = Motion;
        var current = _activities.Current;
        var secondary = motion.SplitMerge && _activities.Secondary?.View.Bubble is not null ? _activities.Secondary : null;
        if (secondary is null) _bubbleHover = false;

        var shownActivity = _bubbleHover ? secondary : current;
        var view = shownActivity?.View ?? _idleView;
        var expanded = view.CanExpand && (_hover || shownActivity?.AutoExpand == true);

        var swapped = !ReferenceEquals(view, _shown);
        MorphSnapshot? ghost = null;
        if (swapped)
        {
            if (motion.Morphing && _shown is not null) ghost = Snapshot();
            HostInner.Content = view;
            // Reshape when the shown view's size changes on its own (e.g. lyrics arrive for the song).
            if (_shown is not null)
            {
                _shown.LayoutChanged -= Render;
                _shown.AccentChanged -= UpdateWash;
            }
            view.LayoutChanged += Render;
            view.AccentChanged += UpdateWash;
            _shown = view;
            UpdateWash();
        }
        view.SetExpanded(expanded);

        State = shownActivity is null && !expanded ? IslandState.Idle
            : expanded ? IslandState.Expanded
            : IslandState.Compact;

        // Content: laid out with room for both layouts, which cross-fade as the island opens / closes. Only retargeted,
        // never reset, so changing your mind halfway reverses smoothly from wherever it is.
        var layout = view.LayoutSize;
        Host.Width = layout.Width;
        Host.Height = layout.Height;
        if (swapped) _blend.Snap(expanded ? 1 : 0); // a new activity: the morph covers the change instead
        else _blend.Target = expanded ? 1 : 0;
        view.Blend(_blend.Value, _blend.IsSettled);

        // Container: momentum carries over (Retarget), and from rest it launches toward the new shape.
        var size = view.CurrentSize;
        _width.Retarget(size.Width, ContainerLaunch);
        _height.Retarget(size.Height, ContainerLaunch);
        _radius.Retarget(expanded ? _expandedRadius : size.Height / 2);

        // Split & merge: the runner-up splits off while the island is a compact pill, and merges back otherwise.
        SetBubble(expanded ? null : secondary, view.CompactSize.Height);

        if (!_hover || !motion.ParallaxTilt)
        {
            _tiltX.Target = 0;
            _tiltY.Target = 0;
        }

        if (swapped) FadeInContent(scaleFrom: 0.88, ghost);
        _loop.Kick();
        UpdateVisibility(); // an important notification breaks through a hide; the island hides again once it's gone
        RetargetAttach();
    }

    /// <summary>Idle floats as a capsule; everything else hangs from the screen edge. Hiding lets go of the edge first.</summary>
    private void RetargetAttach()
    {
        var target = State != IslandState.Idle && !_hidden ? 1 : 0;
        if (_attach.Target == target) return;
        _attach.Target = target;
        _loop.Kick();
    }

    /// <summary>Theme: the capsule's background and effect overlays. Called by <see cref="ThemeManager"/>.</summary>
    /// <param name="darkText">The theme is light (dark text): the glass rim is toned down so it doesn't glare.</param>
    public void ApplyLook(Brush background, string effect, bool texture, double textureOpacity, bool darkText)
    {
        Pill.Fill = background;
        Bubble.Background = background;
        Bridge.Fill = background;
        // Glass is frosted: a fine grain over the tint gives it the look of etched glass (Windows can't blur
        // what's behind an overlay like the island, see ThemeEffects.Glass), plus the rim and highlight.
        var glass = effect == ThemeEffects.Glass;
        PillTexture.Visibility = texture || glass ? Visibility.Visible : Visibility.Collapsed;
        PillTexture.Opacity = texture ? textureOpacity : 0.4;
        if (texture || glass) PillTexture.Fill ??= CreateGrain();
        PillSheen.Visibility = glass ? Visibility.Visible : Visibility.Collapsed;
        PillSheen.Opacity = darkText ? 0.7 : 1;

        // Size the overlays now; otherwise they'd wait for the next spring frame, which won't come while idle.
        OnFrame();
    }

    /// <summary>Theme: island size (the whole window scales) and the open island's (bottom) corner radius.</summary>
    public void ApplyShape(double scale, double expandedRadius)
    {
        var changed = Math.Abs(scale - _scale) > 0.001 || Math.Abs(expandedRadius - _expandedRadius) > 0.01;
        _scale = scale;
        _expandedRadius = expandedRadius;
        Root.LayoutTransform = Math.Abs(scale - 1) < 0.001 ? Transform.Identity : new ScaleTransform(scale, scale);
        Width = BaseWidth * scale;
        Height = BaseHeight * scale;
        PositionWindow();
        if (changed) Render();
    }

    /// <summary>A tile of fine random grain for the "mossy" texture.</summary>
    private static ImageBrush CreateGrain()
    {
        const int size = 128;
        var pixels = new byte[size * size * 4];
        var random = new Random(42);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var v = (byte)random.Next(256);
            pixels[i] = pixels[i + 1] = pixels[i + 2] = v; // grey, BGRA
            pixels[i + 3] = (byte)random.Next(10, 70);
        }
        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        bitmap.Freeze();
        var brush = new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, size, size),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None,
        };
        brush.Freeze();
        return brush;
    }

    private void Housekeeping()
    {
        if (_hwnd == IntPtr.Zero) return;

        _fullscreen = _settings.Get<GeneralSettings>().HideInFullscreen && NativeMethods.IsForegroundFullscreen(_hwnd);
        UpdateVisibility();
        if (_hidden) return;
        NativeMethods.BringToTop(_hwnd);
    }
}
