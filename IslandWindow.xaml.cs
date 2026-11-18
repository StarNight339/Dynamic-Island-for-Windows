using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Core;
using DynamicIsland.Core.Settings;
using DynamicIsland.Views;
using Microsoft.Win32;

namespace DynamicIsland;

public partial class IslandWindow : Window
{
    private const double BaseWidth = 560;
    private const double BaseHeight = 240;
    private const double IslandTop = 6;

    /// <summary>Space between the capsule and the split-off bubble.</summary>
    private const double BubbleGap = 8;


    private double _expandedRadius = 36;
    private double _scale = 1;
    private string _effect = ThemeEffects.Solid;
    private Color _acrylicTint = Colors.Black;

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
        _loop = new SpringLoop(OnFrame, _width, _height, _radius, _pop, _fade, _blend, _morph, _split, _tiltX, _tiltY, _tuck);
        ApplyMotionSettings();

        // The theme overlays move with the capsule (squash + parallax).
        PillTexture.RenderTransform = PillSheen.RenderTransform = PillTransform;
        PillTexture.RenderTransformOrigin = PillSheen.RenderTransformOrigin = new Point(0.5, 0);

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
        ApplyBackdrop();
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
            if (_shown is not null) _shown.LayoutChanged -= Render;
            view.LayoutChanged += Render;
            _shown = view;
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
    }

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

    // ---- Split & merge -----------------------------------------------------------------------------------------

    /// <summary>Splits the bubble off for <paramref name="activity"/>, or merges it back into the capsule (null).</summary>
    private void SetBubble(Activity? activity, double size)
    {
        var view = activity?.View;
        if (!ReferenceEquals(view, _bubbleView))
        {
            if (_bubbleView is not null) _bubbleView.BubbleChanged -= FillBubble;
            _bubbleView = view;
            if (view is not null)
            {
                view.BubbleChanged += FillBubble;
                FillBubble(); // a merging bubble keeps showing its last content until it's gone
            }
        }
        if (view is not null && Math.Abs(size - _bubbleSize) > 0.5 && _split.Value < 0.01)
        {
            _bubbleSize = size;
            Bubble.Width = Bubble.Height = size;
            Bubble.CornerRadius = new CornerRadius(size / 2);
        }
        _split.Target = view is null ? 0 : 1;
    }

    private void FillBubble()
    {
        if (_bubbleView?.Bubble is not { } info) return;
        if (info.Image is not null)
        {
            BubbleArt.Fill = new ImageBrush(info.Image) { Stretch = Stretch.UniformToFill };
            BubbleArt.Visibility = Visibility.Visible;
            BubbleIcon.Visibility = Visibility.Collapsed;
            return;
        }
        BubbleArt.Visibility = Visibility.Collapsed;
        BubbleIcon.Visibility = Visibility.Visible;
        BubbleIcon.Text = info.Icon;
        if (BadgeFill.IsFluentGlyph(info.Icon))
        {
            BubbleIcon.SetResourceReference(StyleProperty, "Icon");
            BubbleIcon.ClearValue(System.Windows.Controls.TextBlock.FontFamilyProperty);
        }
        else
        {
            BubbleIcon.ClearValue(StyleProperty);
            BubbleIcon.FontFamily = new FontFamily("Segoe UI Symbol");
        }
        BubbleIcon.Foreground = info.Accent;
    }

    /// <summary>Places the bubble and the gooey neck for the current split amount; returns the capsule's sideways shift.</summary>
    private double LayoutBubble(double pillWidth, double pillHeight, double pillRadius)
    {
        var split = _split.Value; // may overshoot past 1 with a bouncy spring
        var d = _bubbleSize;
        var shift = -(BubbleGap + d) / 2 * split; // keep capsule + bubble centred as a pair
        MainShift.X = shift;

        if (split < 0.01)
        {
            Bubble.Visibility = Bridge.Visibility = Visibility.Collapsed;
            return shift;
        }
        Bubble.Visibility = Visibility.Visible;

        // Merged, the bubble hides under the capsule's right end; split, it sits a gap to its right.
        var pillRight = shift + pillWidth / 2;
        var centre = pillRight - d / 2 + (BubbleGap + d) * split;
        var scale = Math.Clamp(0.5 + 0.5 * split, 0.5, 1.1);
        BubbleShift.X = centre;
        BubbleScale.ScaleX = BubbleScale.ScaleY = scale;
        Bubble.Opacity = Bridge.Opacity = Math.Clamp(split * 3, 0, 1);

        // Metaball between the capsule's round right end and the bubble.
        var r1 = Math.Min(pillRadius, pillHeight / 2);
        DrawBridge(new Point(pillRight - r1, pillHeight / 2), r1, new Point(centre, d / 2), d / 2 * scale);
        return shift;
    }

    /// <summary>
    /// The gooey neck: as capsule and bubble come close, their outlines reach for each other and join like two drops
    /// of liquid; pulled apart, the neck thins and snaps (<see cref="Metaball"/>). Island coordinates, centre line x = 0.
    /// </summary>
    private void DrawBridge(Point c1, double r1, Point c2, double r2)
    {
        if (Metaball.Between(c1, r1, c2, r2) is not { } m)
        {
            Bridge.Visibility = Visibility.Collapsed;
            return;
        }
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(m.P1, true, true);
            g.BezierTo(m.H1, m.H3, m.P3, true, true);
            g.LineTo(m.P4, true, true);
            g.BezierTo(m.H4, m.H2, m.P2, true, true);
        }
        geometry.Freeze();
        Bridge.Data = geometry;
        Bridge.Visibility = Visibility.Visible;
    }

    // ---- Every frame -------------------------------------------------------------------------------------------

    /// <summary>Called every animation frame with the spring values.</summary>
    private void OnFrame()
    {
        var width = Math.Max(0, _width.Value);
        var height = Math.Max(0, _height.Value);
        var radius = Math.Min(Math.Max(0, _radius.Value), Math.Min(width, height) / 2);
        var (shrink, pop) = DotHide(ref width, ref height, ref radius);
        Pill.Width = width;
        Pill.Height = height;
        Pill.CornerRadius = new CornerRadius(radius);
        foreach (var overlay in (ReadOnlySpan<System.Windows.Controls.Border>)[PillTexture, PillSheen])
        {
            if (overlay.Visibility != Visibility.Visible) continue;
            overlay.Width = width;
            overlay.Height = height;
            overlay.CornerRadius = new CornerRadius(radius);
        }

        // Squash & stretch: the container stretches along the way it's growing, by how fast it grows (strain rate).
        // Only the container: the content is clipped to the stretched shape but keeps its own proportions.
        var (sx, sy) = Motion.SquashStretch ? Squash(width, height) : (1.0, 1.0);
        PillSquash.ScaleX = sx;
        PillSquash.ScaleY = sy;
        var shapeW = width * sx;
        var shapeH = height * sy;
        var shapeR = radius * Math.Min(sx, sy);

        // Parallax & tilt: the capsule moves a little, the content more and skewed, the sheen follows the light.
        var tx = _tiltX.Value;
        var ty = _tiltY.Value;
        PillParallax.X = tx * 1.5;
        PillParallax.Y = ty * 1;
        HostParallax.X = tx * 4;
        HostParallax.Y = ty * 2.5;
        if (!double.IsNaN(Host.Width) && !double.IsNaN(Host.Height))
        {
            HostSkew.CenterX = Host.Width / 2;
            HostSkew.CenterY = Host.Height / 2;
        }
        HostSkew.AngleY = tx * 1.2;
        HostSkew.AngleX = -ty * 0.8;
        SheenBrush.StartPoint = new Point(0.5 - 0.5 * tx, -0.25 * ty);
        SheenBrush.EndPoint = new Point(0.5 + 0.5 * tx, 1 - 0.25 * ty);

        HostScale.ScaleX = HostScale.ScaleY = _pop.Value;
        // Hiding: the content fades out first, before the capsule has shrunk much (and comes back last on show).
        HostInner.Opacity = Math.Clamp(_fade.Value, 0, 1) * (1 - SmoothStep(Math.Clamp(shrink / 0.4, 0, 1)));
        _shown?.Blend(_blend.Value, _blend.IsSettled);
        ApplyMorph();

        // Content sits centred above the capsule; clip it (and the morph ghost) to the container's current shape.
        Host.Clip = CapsuleClip(double.IsNaN(Host.Width) ? shapeW : Host.Width, shapeW, shapeH, shapeR);
        if (Ghost.Visibility == Visibility.Visible) Ghost.Clip = CapsuleClip(Ghost.Width, shapeW, shapeH, shapeR);

        LayoutBubble(shapeW, shapeH, shapeR);
        if (shrink > 0) // the bubble melts away while the capsule shrinks
        {
            var keep = 1 - SmoothStep(Math.Clamp(shrink * 2, 0, 1));
            Bubble.Opacity *= keep;
            Bridge.Opacity *= keep;
        }
        LayoutDot(height, pop);
        if (_effect == ThemeEffects.Acrylic && !_hidden) ClipBackdrop();
    }

    // ---- Hide / show: shrink to a dot --------------------------------------------------------------------------

    /// <summary>0..1 → 0..1 with zero slope at both ends, so shape changes ease in and out instead of starting hard.</summary>
    private static double SmoothStep(double x) => x * x * (3 - 2 * x);

    /// <summary>Diameter of the dot the island shrinks into before it pops away.</summary>
    private const double DotSize = 10;

    /// <summary>Share of the hide spent shrinking into the dot; the rest is the dot popping away.</summary>
    private const double DotShrinkEnd = 0.8;

    /// <summary>
    /// Hiding (<see cref="_tuck"/> 0 → 1): the capsule springs smaller and rounder toward its own centre until it's a
    /// dot. Showing grows it back out of the dot; with a bouncy spring it swells a little past its size and settles.
    /// Adjusts the capsule's shape in place and returns how far it has shrunk and how far the dot has popped (0..1).
    /// </summary>
    private (double Shrink, double Pop) DotHide(ref double width, ref double height, ref double radius)
    {
        var t = _tuck.Value;
        if (Math.Abs(t) < 0.0005)
        {
            TuckShift.Y = 0;
            return (0, 0);
        }

        var shrink = Math.Clamp(t / DotShrinkEnd, -0.08, 1); // below 0: the show's overshoot, a touch bigger
        var fullHeight = height;
        width = Math.Max(0, width + (DotSize - width) * shrink);
        height = Math.Max(0, height + (DotSize - height) * shrink);
        radius = Math.Min(radius + (DotSize / 2 - radius) * Math.Max(shrink, 0), Math.Min(width, height) / 2);
        TuckShift.Y = (fullHeight - height) / 2; // shrink toward the centre, not the top
        return (shrink, SmoothStep(Math.Clamp((t - DotShrinkEnd) / (1 - DotShrinkEnd), 0, 1)));
    }

    /// <summary>The dot pops away: it scales to nothing about its own centre. Fully gone, the island is click-through.</summary>
    private void LayoutDot(double height, double pop)
    {
        TuckScale.CenterX = MainShift.X;
        TuckScale.CenterY = height / 2;
        TuckScale.ScaleX = TuckScale.ScaleY = 1 - pop;
        if (_hidden && _tuck.Target >= 1 && _tuck.IsSettled) Root.Opacity = 0;
    }

    private (double X, double Y) Squash(double width, double height)
    {
        if (width < 1 || height < 1) return (1, 1);
        var strain = Math.Clamp((_width.Velocity / width - _height.Velocity / height) * 0.008, -0.045, 0.045);
        return (1 + strain * 0.5, 1 - strain);
    }

    private Geometry CapsuleClip(double layerWidth, double width, double height, double radius)
    {
        var offsetX = (layerWidth - width) / 2 + PillParallax.X;
        return new RectangleGeometry(new Rect(offsetX, PillParallax.Y, width, height), radius, radius);
    }

    /// <summary>Theme: the capsule's background and effect overlays. Called by <see cref="ThemeManager"/>.</summary>
    public void ApplyLook(Brush background, string effect, bool texture, double textureOpacity, Color acrylicTint)
    {
        Pill.Background = background;
        Bubble.Background = background;
        Bridge.Fill = background;
        PillTexture.Visibility = texture ? Visibility.Visible : Visibility.Collapsed;
        PillTexture.Opacity = textureOpacity;
        if (texture) PillTexture.Background ??= CreateGrain();
        PillSheen.Visibility = effect is ThemeEffects.Glass or ThemeEffects.Acrylic ? Visibility.Visible : Visibility.Collapsed;

        _effect = effect;
        _acrylicTint = acrylicTint;
        ApplyBackdrop();
        // Size the overlays now; otherwise they'd wait for the next spring frame, which won't come while idle.
        OnFrame();
    }

    /// <summary>Theme: island size (the whole window scales) and the expanded corner radius.</summary>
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

    /// <summary>Real blur behind the capsule (Acrylic), or none.</summary>
    private void ApplyBackdrop()
    {
        if (_hwnd == IntPtr.Zero) return;
        if (_effect == ThemeEffects.Acrylic && !_hidden)
        {
            NativeMethods.SetAcrylic(_hwnd, _acrylicTint.A, _acrylicTint.R, _acrylicTint.G, _acrylicTint.B);
        }
        else
        {
            NativeMethods.ClearAcrylic(_hwnd);
            NativeMethods.ClearWindowRegion(_hwnd);
        }
    }

    /// <summary>
    /// Windows blurs the whole window rectangle, so cut the window to the capsule's (and bubble's) current shape in
    /// device pixels. The island is centred horizontally, <see cref="IslandTop"/> below the top, all scaled by the
    /// theme size.
    /// </summary>
    private void ClipBackdrop()
    {
        if (_hwnd == IntPtr.Zero || PresentationSource.FromVisual(this)?.CompositionTarget is not { } target) return;
        var toDevice = target.TransformToDevice;
        var sx = toDevice.M11 * _scale;
        var sy = toDevice.M22 * _scale;

        // Squash, split shift and parallax move the capsule; the hide dot scales everything about the capsule's
        // centre (Pill.Width / Height already are the shrunk shape).
        var s = TuckScale.ScaleX;
        var centreX = BaseWidth / 2 + MainShift.X;
        var centreY = IslandTop + TuckShift.Y + Pill.Height / 2;
        var width = Pill.Width * PillSquash.ScaleX * s;
        var height = Pill.Height * PillSquash.ScaleY * s;
        var radius = Pill.CornerRadius.TopLeft * Math.Min(PillSquash.ScaleX, PillSquash.ScaleY) * s;
        var left = centreX + PillParallax.X * s - width / 2;
        var top = centreY + (PillParallax.Y - Pill.Height / 2) * s;
        Span<(int, int, int, int, int)> rects = stackalloc (int, int, int, int, int)[2];
        rects[0] = DeviceRect(left, top, width, height, radius);
        var count = 1;

        if (Bubble.Visibility == Visibility.Visible && Bubble.Opacity > 0.05)
        {
            var d = _bubbleSize * BubbleScale.ScaleX * s;
            var bx = centreX + (BaseWidth / 2 + BubbleShift.X - centreX) * s;
            var by = centreY + (IslandTop + TuckShift.Y + _bubbleSize / 2 - centreY) * s;
            rects[1] = DeviceRect(bx - d / 2, by - d / 2, d, d, d / 2);
            count = 2;
        }
        NativeMethods.SetRoundWindowRegion(_hwnd, rects[..count]);

        (int, int, int, int, int) DeviceRect(double l, double t, double w, double h, double r) =>
            ((int)Math.Floor(l * sx), (int)Math.Floor(t * sy),
             (int)Math.Ceiling((l + w) * sx), (int)Math.Ceiling((t + h) * sy), (int)Math.Round(r * 2 * sx));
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
        if (!_hidden) NativeMethods.BringToTop(_hwnd);
    }

    /// <summary>Hides or shows the island when the user's choice, the fullscreen state or the current activity changes.</summary>
    private void UpdateVisibility(bool animate = true)
    {
        if (_hwnd == IntPtr.Zero) return;
        var hide = IslandVisibility.ShouldHide(UserHidden, _fullscreen, _activities.Current);
        if (hide == _hidden && animate) return;
        var changed = hide != _hidden;
        _hidden = hide;

        // The blur is drawn by Windows, not WPF, so fading Root out wouldn't hide it.
        if (_effect == ThemeEffects.Acrylic)
        {
            if (hide)
            {
                NativeMethods.ClearAcrylic(_hwnd);
                NativeMethods.ClearWindowRegion(_hwnd);
            }
            else
            {
                ApplyBackdrop();
                ClipBackdrop();
            }
        }
        // Opacity 0 keeps the window alive but makes every pixel click-through.
        if (animate && Motion.ShrinkToHide)
        {
            // Shrinks into a dot that pops away (LayoutDot sets opacity 0 once it's gone), or grows back out of it.
            Root.BeginAnimation(OpacityProperty, null);
            Root.Opacity = 1;
            // Hiding: critically damped, aimed a little past the end so the pop finishes in finite time instead of
            // creeping. Showing: the island's own bounce (capped so it can't wobble), so it swells and settles.
            // Momentum carries over either way, so hide → show halfway reverses smoothly.
            var p = SpringParams.FromSettings(Motion);
            _tuck.Configure(hide
                ? p.WithStiffness(0.55).Critical()
                : p.WithStiffness(0.6).WithDampingRatio(Math.Max(p.DampingRatio, 0.55)));
            _tuck.Retarget(hide ? 1.06 : 0);
            _loop.Kick();
        }
        else
        {
            // Starting hidden: sit as the (popped) dot, so the first show grows out of it.
            _tuck.Snap(!animate && hide && Motion.ShrinkToHide ? 1.06 : 0);
            OnFrame();
            if (animate)
                Root.BeginAnimation(OpacityProperty, new DoubleAnimation(hide ? 0 : 1, TimeSpan.FromMilliseconds(200)));
            else
            {
                Root.BeginAnimation(OpacityProperty, null);
                Root.Opacity = hide ? 0 : 1;
            }
        }

        if (hide)
        {
            // Nobody can reach a hidden island; let go of hover so the quick panel / shelf close.
            _hoverDelay.Stop();
            _leaveDelay.Stop();
            if (_hover)
            {
                _hover = false;
                _bubbleHover = false;
                HoverEnded?.Invoke();
            }
        }
        else
        {
            NativeMethods.BringToTop(_hwnd); // break through over a fullscreen app right away
        }
        if (changed) HiddenChanged?.Invoke(hide);
    }

    private void Island_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _leaveDelay.Stop();
        if (!_hover) _hoverDelay.Start();
    }

    private void Island_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _hoverDelay.Stop();
        if (_hover) _leaveDelay.Start();
    }

    /// <summary>Parallax & tilt: lean the open island toward the pointer.</summary>
    private void Island_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_hover || _hidden || !Motion.ParallaxTilt || Pill.ActualWidth < 1 || Pill.ActualHeight < 1) return;
        var p = e.GetPosition(Pill);
        _tiltX.Target = Math.Clamp(p.X / Pill.ActualWidth * 2 - 1, -1, 1);
        _tiltY.Target = Math.Clamp(p.Y / Pill.ActualHeight * 2 - 1, -1, 1);
        _loop.Kick();
    }

    private void Island_MouseRightButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        // Count as hovering right away so leaving the island reliably raises HoverEnded.
        _hoverDelay.Stop();
        _hover = true;
        _bubbleHover = false;
        QuickPanelRequested?.Invoke();
    }

    /// <summary>
    /// Re-reads where the cursor is and closes the island if it's gone. Needed after dragging a file out of the
    /// island: the OLE drag loop swallows the MouseLeave, so the island would otherwise stay open.
    /// </summary>
    public void RecheckHover()
    {
        _dragWatch.Stop();
        _dragWatch.Start();
        CheckCursorAfterDrag();
    }

    /// <summary>
    /// Until WPF sees the mouse again (MouseEnter), watch the cursor ourselves: it may leave over transparent pixels,
    /// which send no messages, and then MouseLeave never comes.
    /// </summary>
    private void CheckCursorAfterDrag()
    {
        if (!_hover || Island.IsMouseOver)
        {
            _dragWatch.Stop();
            return;
        }
        if (!NativeMethods.GetCursorPos(out var x, out var y) || PresentationSource.FromVisual(Pill) is null) return;
        var p = Pill.PointFromScreen(new Point(x, y));
        var inside = p.X >= 0 && p.Y >= 0 && p.X <= Pill.ActualWidth && p.Y <= Pill.ActualHeight;
        if (inside) return;

        _dragWatch.Stop();
        _hoverDelay.Stop();
        _leaveDelay.Start();
    }

    private bool IsExternalFileDrag(DragEventArgs e) =>
        AcceptsFiles && e.Data.GetDataPresent(DataFormats.FileDrop) && !e.Data.GetDataPresent(FileActions.ShelfDragFormat);

    private void Island_DragEnter(object sender, DragEventArgs e)
    {
        // DragLeave/DragEnter also fire when moving between the island's own children, so the leave delay smooths that out.
        _leaveDelay.Stop();
        if (!IsExternalFileDrag(e))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;

        // Open straight away so the island grows into a big drop zone.
        _hoverDelay.Stop();
        _hover = true;
        _bubbleHover = false;
        FileDragEntered?.Invoke();
        Render();
    }

    private void Island_DragOver(object sender, DragEventArgs e)
    {
        _leaveDelay.Stop();
        e.Effects = IsExternalFileDrag(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Island_DragLeave(object sender, DragEventArgs e)
    {
        if (_hover) _leaveDelay.Start();
    }

    private void Island_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (!IsExternalFileDrag(e) || e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;
        e.Effects = DragDropEffects.Copy;
        _leaveDelay.Stop();
        FilesDropped?.Invoke(files);
        RecheckHover();
    }
}
