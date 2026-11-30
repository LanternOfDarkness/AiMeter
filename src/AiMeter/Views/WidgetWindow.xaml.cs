using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using AiMeter.Managers;
using AiMeter.Models;
using AiMeter.ViewModels;
using AiMeter.Windowing;

namespace AiMeter.Views;

public partial class WidgetWindow : Window
{
    private readonly WidgetViewModel _viewModel;
    private readonly ITaskbarEdgeService _edgeService;
    private bool _isHovered;
    private bool _positionApplied;

    // The effective mode rendered before the latest change. A Deskband -> Taskbar fallback is
    // the only transition that re-anchors the dock; Compact keeps its position.
    private WidgetLayoutMode _lastEffectiveMode;

    private HwndSource? _hwndSource;

    // "Game mode": true while the widget is click-through (WS_EX_TRANSPARENT). Applied
    // automatically whenever a borderless-fullscreen app (a game) is foreground on the
    // widget's own monitor, so the mouse passes straight through to the game instead of
    // being captured by the topmost widget - and cleared again the moment a normal window
    // returns. Tracked so we only call SetWindowLong on an actual transition.
    private bool _clickThrough;

    /// <summary>
    /// True when the user deliberately hid the widget (via the Hide command). Lets the
    /// self-heal timer distinguish "user wants it gone" from "something external made it
    /// disappear" (e.g. the Snipping Tool's own topmost overlay hiding us mid-screenshot).
    /// </summary>
    public bool IsUserHidden { get; internal set; }

    /// <summary>User-initiated hide: marks the widget as intentionally hidden.</summary>
    public void HideByUser()
    {
        IsUserHidden = true;
        Hide();
    }

    // Self-heal: layered on top of the event-driven foreground hook below, because that hook
    // can only re-assert topmost while already visible - it cannot recover a window that some
    // external process hid (e.g. the Snipping Tool's own topmost overlay hiding us mid-shot).
    // A low-frequency poll re-shows and re-asserts in that case.
    private DispatcherTimer? _selfHealTimer;

    // Foreground-change hook: re-assert topmost whenever any window (incl. the taskbar)
    // becomes foreground. This is the mechanism that actually stops the flicker - when the
    // taskbar (itself topmost) is clicked, Explorer reorders *it* to the front of the topmost
    // band; that reorder happens on the taskbar's own HWND and never sends our window any
    // WM_WINDOWPOSCHANGING message, so a hook on our own window cannot see or prevent it. We
    // have to react to the foreground-change event and immediately push ourselves back above
    // it. Event-driven, so it costs nothing between focus changes - no polling required.
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private WinEventDelegate? _winEventProc;
    private IntPtr _winEventHook;

    private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    // Click-through: the OS hit-tests mouse messages *through* a WS_EX_TRANSPARENT window to
    // whatever is beneath it, so the widget stays visible/topmost but never captures the
    // mouse. WS_EX_TRANSPARENT only passes the mouse through reliably on a layered window;
    // AllowsTransparency="True" already makes this one layered, but we set WS_EX_LAYERED
    // explicitly alongside it to avoid depending on that implicitly.
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_LAYERED = 0x00080000;

    private const int WM_WINDOWPOSCHANGING = 0x0046;

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    // Height of the stacked hover pill; keeps a vertical dock from growing on hover.
    private const double VerticalTaskbarMinHeight = 80;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);

    private const uint GW_HWNDPREV = 3;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    public WidgetWindow(WidgetViewModel viewModel, ITaskbarEdgeService edgeService)
    {
        InitializeComponent();
        DataContext = viewModel;
        _viewModel = viewModel;
        _lastEffectiveMode = viewModel.EffectiveLayoutMode;
        _edgeService = edgeService;
        _edgeService.Changed += EdgeService_Changed;

        // SizeToContent means the window is still small (no metrics loaded yet) the
        // first time it's shown, then grows once data/format changes arrive - so
        // positioning has to react to size changes, not just the first Loaded.
        Loaded += OnLoaded;
        SizeChanged += (s, e) => KeepOnScreen();
        Closed += (s, e) =>
        {
            _selfHealTimer?.Stop();
            RemoveForegroundHook();
            _edgeService.Changed -= EdgeService_Changed;
            _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            SystemParameters.StaticPropertyChanged -= SystemParameters_StaticPropertyChanged;
        };

        // Opacity depends on config (enabled/level) which can change live from the
        // settings slider, plus the transient hover state.
        _viewModel.Config.PropertyChanged += Config_PropertyChanged;

        // The host manager resolves a config change into the effective mode; re-apply the
        // window behavior once that resolved value lands.
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    /// <summary>
    /// Sets up the window as a true always-on-top, non-activating tool window and installs a
    /// WM_WINDOWPOSCHANGING hook that forces any z-order change targeting *our own* window
    /// back to HWND_TOPMOST before it takes effect. This catches direct attempts to move us
    /// out of the topmost band, but it can't see a sibling topmost window (like the taskbar)
    /// reordering itself above us - that reorder never touches our HWND. The foreground-change
    /// hook installed alongside it (see InstallForegroundHook) is what actually handles that
    /// case, by reacting the instant the taskbar becomes foreground.
    /// </summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var hwnd = new WindowInteropHelper(this).Handle;

        var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);

        InstallForegroundHook();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_WINDOWPOSCHANGING)
        {
            var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);

            // Z-order-neutral updates (activation state changes and the like) must stay
            // z-order-neutral: forcing this layered window back to the front of the topmost
            // band on each one is what makes the widget blink when the taskbar takes focus.
            if ((pos.flags & SWP_NOZORDER) != 0) return IntPtr.Zero;

            // When the user has turned off "show over fullscreen", yield to a fullscreen app
            // (a game etc.) instead of forcing ourselves back above its own topmost surface.
            if (_viewModel.Config.ShowOverFullscreen || !IsForegroundWindowFullscreen())
            {
                pos.hwndInsertAfter = HWND_TOPMOST;
                Marshal.StructureToPtr(pos, lParam, true);
            }
        }

        return IntPtr.Zero;
    }

    private void InstallForegroundHook()
    {
        if (_winEventHook != IntPtr.Zero) return;

        // Keep the delegate in a field so the GC doesn't collect it while the hook lives.
        _winEventProc = OnForegroundChanged;
        _winEventHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _winEventProc, 0, 0, WINEVENT_OUTOFCONTEXT);
    }

    private void RemoveForegroundHook()
    {
        if (_winEventHook == IntPtr.Zero) return;
        UnhookWinEvent(_winEventHook);
        _winEventHook = IntPtr.Zero;
        _winEventProc = null;
    }

    private void OnForegroundChanged(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        ReassertTopmost();

        // A foreground change is exactly the transition into or out of a fullscreen game, so
        // re-evaluate click-through here (the same event that drives topmost re-assertion).
        ApplyClickThrough();
    }

    private void ReassertTopmost()
    {
        if (!IsVisible) return;

        // When the user has turned off "show over fullscreen", yield to a fullscreen app (a
        // game etc.): skip the re-assert so its own topmost surface stays above the widget.
        if (!_viewModel.Config.ShowOverFullscreen && IsForegroundWindowFullscreen()) return;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        // Already the front of the z-order: a TOPMOST assert would be a redundant reorder of
        // this layered window (visible as a blink), and Explorer can only push us below with a
        // genuine z-order change, which the WM_WINDOWPOSCHANGING guard intercepts anyway.
        if (GetWindow(hwnd, GW_HWNDPREV) == IntPtr.Zero) return;

        // Push back to the top of the z-order without activating (so we never steal focus
        // from whatever the user just clicked, including the taskbar).
        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    /// <summary>
    /// Turns click-through on while a borderless-fullscreen game is foreground on the widget's
    /// own monitor, and off otherwise. This is the "Game mode" behavior: the widget stays a
    /// pure visual overlay over the game (topmost, visible) but the mouse passes straight
    /// through it, so hovering the widget no longer pulls the cursor/focus away from the game.
    /// </summary>
    private void ApplyClickThrough() => SetClickThrough(ShouldBeClickThrough());

    /// <summary>
    /// True when the foreground window is fullscreen (covers its whole monitor - a game, not a
    /// merely maximized window that stops at the work area) *and* that monitor is the same one
    /// the widget sits on. The same-monitor guard keeps a widget on a second display fully
    /// interactive while a game is fullscreen on the primary - it isn't over the game there,
    /// so there's no reason to make it non-interactive.
    /// </summary>
    private bool ShouldBeClickThrough()
    {
        var selfHwnd = new WindowInteropHelper(this).Handle;
        if (selfHwnd == IntPtr.Zero) return false;

        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == selfHwnd) return false;
        if (!GetWindowRect(fg, out var wr)) return false;

        var fgMonitor = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
        if (fgMonitor == IntPtr.Zero) return false;

        var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(fgMonitor, ref info)) return false;

        var m = info.rcMonitor;
        var fullscreen = wr.Left <= m.Left && wr.Top <= m.Top && wr.Right >= m.Right && wr.Bottom >= m.Bottom;
        if (!fullscreen) return false;

        return MonitorFromWindow(selfHwnd, MONITOR_DEFAULTTONEAREST) == fgMonitor;
    }

    private void SetClickThrough(bool on)
    {
        if (on == _clickThrough) return;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        // Only WS_EX_TRANSPARENT is toggled - WS_EX_LAYERED is left set (WPF's transparency
        // relies on it, so clearing it would break the window's own compositing).
        exStyle = on
            ? exStyle | WS_EX_TRANSPARENT | WS_EX_LAYERED
            : exStyle & ~WS_EX_TRANSPARENT;
        SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
        _clickThrough = on;

        // Once click-through is on, no more MouseEnter/Leave arrive, so a hover that was in
        // progress would otherwise stay stuck at HoverOpacity. Reset to the resting look.
        if (on && _isHovered)
        {
            _isHovered = false;
            ApplyOpacity();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        RefreshTaskbarEdge();
        ApplyModeBehavior();
        ApplyInitialPosition();
        ApplyOpacity();
        StartSelfHealTimer();
        ApplyClickThrough();

        // Covers resolution/DPI/taskbar-thickness changes on the current monitor - Taskbar
        // mode's docked height and position both depend on the work area.
        SystemParameters.StaticPropertyChanged += SystemParameters_StaticPropertyChanged;
    }

    private void SystemParameters_StaticPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.WorkArea))
        {
            Dispatcher.BeginInvoke(RefreshEdgeAndRedock);
        }
    }

    /// <summary>
    /// Applies the current <see cref="WidgetLayoutMode"/>'s window behavior: Taskbar mode
    /// sizes the window to the detected taskbar (a fixed height along a horizontal
    /// bottom/top dock, a fixed width along a vertical left/right one - see
    /// <see cref="KeepOnScreen"/>); Compact mode auto-sizes both.
    /// </summary>
    private void ApplyModeBehavior()
    {
        if (_viewModel.EffectiveLayoutMode == WidgetLayoutMode.Taskbar)
        {
            var (monitor, work) = GetMonitorAndWorkBoundsForWindow();
            var (edge, thickness) = _edgeService.DetectForMonitor(monitor, work);
            _viewModel.TaskbarEdge = edge;

            if (edge is TaskbarEdge.Left or TaskbarEdge.Right)
            {
                // SizeToContent="Height" measures content's width with an effectively
                // unconstrained pass, so MaxWidth is the hard ceiling that actually keeps the
                // window at the taskbar thickness. MinHeight stops the stacked hover pill from
                // growing the window on hover and firing SizeChanged.
                SizeToContent = SizeToContent.Height;
                Width = thickness;
                MaxWidth = thickness;
                MinHeight = VerticalTaskbarMinHeight;
                ClearValue(HeightProperty);
                ClearValue(MaxHeightProperty);
            }
            else
            {
                SizeToContent = SizeToContent.Width;
                Height = thickness;

                // SizeToContent="Width" still measures content's height with an effectively
                // unconstrained pass and can silently grow the window past the explicit Height
                // above if that content (metric columns, loading skeleton) wants more room -
                // empirically confirmed via diagnostics, not just a documentation assumption.
                // MaxHeight is a hard ceiling WPF's layout system does enforce, so it's what
                // actually keeps the horizontal dock pinned to the taskbar thickness.
                MaxHeight = thickness;
                ClearValue(WidthProperty);
                ClearValue(MaxWidthProperty);
                ClearValue(MinHeightProperty);
            }
        }
        else if (SizeToContent != SizeToContent.WidthAndHeight)
        {
            ClearValue(WidthProperty);
            ClearValue(MaxWidthProperty);
            ClearValue(MinHeightProperty);
            ClearValue(HeightProperty);
            ClearValue(MaxHeightProperty);
            SizeToContent = SizeToContent.WidthAndHeight;
        }

        KeepOnScreen();
    }

    /// <summary>
    /// Reads the taskbar edge into the view model: the primary taskbar's edge while the
    /// deskband is docked (it lives on the primary taskbar), otherwise the edge for the
    /// floating window's current monitor.
    /// </summary>
    private void RefreshTaskbarEdge()
    {
        if (_viewModel.EffectiveLayoutMode == WidgetLayoutMode.Deskband)
        {
            _viewModel.TaskbarEdge = _edgeService.PrimaryEdge;
            return;
        }

        var (monitor, work) = GetMonitorAndWorkBoundsForWindow();
        _viewModel.TaskbarEdge = _edgeService.DetectForMonitor(monitor, work).Edge;
    }

    /// <summary>
    /// Re-applies the dock when the taskbar's edge or thickness changes - including while the
    /// floating window is hidden in Deskband mode, so it is already correct when shown again.
    /// </summary>
    private void EdgeService_Changed(object? sender, EventArgs e)
        => Dispatcher.BeginInvoke(RefreshEdgeAndRedock);

    /// <summary>
    /// Re-detects the taskbar edge and re-applies the mode behavior, then restores the
    /// along-edge offset if the dock flipped between the horizontal and vertical axis. Called
    /// for the service's change event and for work-area changes.
    /// </summary>
    private void RefreshEdgeAndRedock()
    {
        var wasVertical = _viewModel.IsVerticalTaskbar;
        RefreshTaskbarEdge();
        ApplyModeBehavior();
        if (wasVertical != _viewModel.IsVerticalTaskbar)
        {
            RestoreDockOffset();
        }
    }

    private void StartSelfHealTimer()
    {
        _selfHealTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _selfHealTimer.Tick += OnSelfHealTick;
        _selfHealTimer.Start();
    }

    private void OnSelfHealTick(object? sender, EventArgs e)
    {
        if (IsUserHidden) return;

        if (!IsVisible)
        {
            Show();
        }

        ReassertTopmost();

        // Belt-and-suspenders: recover the correct click-through state if a foreground change
        // was ever missed (e.g. a game that goes fullscreen without a foreground event).
        ApplyClickThrough();
    }

    /// <summary>
    /// Restores the saved position if the user has moved the widget before; otherwise
    /// falls back to the bottom-right taskbar corner (Compact) or centers along the docked
    /// edge (Taskbar). Only runs once so a later SizeChanged (e.g. a layout toggle) never snaps
    /// the widget back. Taskbar mode restores WidgetLeft on a horizontal dock and
    /// TaskbarDockTop on a vertical one (see WidgetViewModel.PersistPosition).
    /// </summary>
    private void ApplyInitialPosition()
    {
        if (_positionApplied) return;
        _positionApplied = true;

        var config = _viewModel.Config;

        if (_viewModel.EffectiveLayoutMode == WidgetLayoutMode.Taskbar)
        {
            RefreshTaskbarEdge();
            var (_, work) = GetMonitorAndWorkBoundsForWindow();
            if (_viewModel.IsVerticalTaskbar)
            {
                UpdateLayout();
                this.Top = config.TaskbarDockTop ?? work.Top + (work.Height - this.ActualHeight) / 2;
            }
            else
            {
                this.Left = config.WidgetLeft ?? work.Left + (work.Width - this.ActualWidth) / 2;
            }

            KeepOnScreen();
            return;
        }

        if (config.WidgetLeft is double left && config.WidgetTop is double top)
        {
            this.Left = left;
            this.Top = top;
            KeepOnScreen();
        }
        else
        {
            AnchorToBottomRight();
        }
    }

    /// <summary>
    /// Restores the offset along a newly vertical/horizontal dock axis. Each axis keeps its own
    /// saved value, so switching between a horizontal and a vertical taskbar restores that axis
    /// instead of dropping it. Never saves anything itself.
    /// </summary>
    private void RestoreDockOffset()
    {
        if (!_positionApplied || _viewModel.EffectiveLayoutMode != WidgetLayoutMode.Taskbar) return;

        var config = _viewModel.Config;
        var (_, work) = GetMonitorAndWorkBoundsForWindow();
        if (_viewModel.IsVerticalTaskbar)
        {
            UpdateLayout();
            this.Top = config.TaskbarDockTop ?? work.Top + (work.Height - this.ActualHeight) / 2;
        }
        else
        {
            this.Left = config.WidgetLeft ?? work.Left + (work.Width - this.ActualWidth) / 2;
        }

        KeepOnScreen();
    }

    private void AnchorToBottomRight()
    {
        var workArea = SystemParameters.WorkArea;
        this.Left = workArea.Right - this.ActualWidth - 20;
        this.Top = workArea.Bottom - this.ActualHeight - 20;
    }

    /// <summary>
    /// Re-anchors the widget after a size/position/mode change. In Taskbar mode this docks
    /// flush to the detected taskbar edge (bottom/top/left/right) - deliberately overlapping
    /// the taskbar rather than floating just above it, matching Compact mode's existing "sits
    /// over the taskbar" behavior. The axis across the edge is actively re-forced (not merely
    /// left alone), since <c>DragMove()</c> moves both axes and can't be constrained mid-drag,
    /// and the position along the edge is clamped there. In Compact mode it clamps the current
    /// top-left into the full bounds of the widget's own monitor, without re-anchoring, so the
    /// widget keeps the position the user dragged it to even as its size changes. Clamping
    /// against the full monitor (not its work area) deliberately lets the Compact widget sit
    /// over the taskbar too, while still stopping at the physical screen edge; clamping against
    /// the window's own monitor (not just the primary) also stops a widget on a secondary
    /// display from snapping back to the primary on every size change.
    /// </summary>
    private void KeepOnScreen()
    {
        if (!_positionApplied) return;

        var (monitor, _) = GetMonitorAndWorkBoundsForWindow();

        if (_viewModel.EffectiveLayoutMode == WidgetLayoutMode.Taskbar)
        {
            var edge = _viewModel.TaskbarEdge;
            var offset = _viewModel.IsVerticalTaskbar ? this.Top : this.Left;
            var (left, top) = ScreenMath.DockPosition(
                edge, monitor.Left, monitor.Top, monitor.Width, monitor.Height,
                this.ActualWidth, this.ActualHeight, offset);
            this.Left = left;
            this.Top = top;
            return;
        }

        // Clamp against the visible border, not the window's full size: RootBorder reserves
        // a transparent Margin for the drop shadow's blur, so clamping the whole window to
        // the monitor left that margin's worth of empty screen between the visible edge and
        // the true screen edge - the widget could never be dragged flush against it.
        var margin = RootBorder.Margin;
        var visibleWidth = this.ActualWidth - margin.Left - margin.Right;
        var visibleHeight = this.ActualHeight - margin.Top - margin.Bottom;

        var (visibleLeft, visibleTop) = ScreenMath.ClampToBounds(
            this.Left + margin.Left, this.Top + margin.Top, visibleWidth, visibleHeight,
            monitor.Left, monitor.Top, monitor.Width, monitor.Height);

        this.Left = visibleLeft - margin.Left;
        this.Top = visibleTop - margin.Top;
    }

    /// <summary>
    /// Returns both the full monitor bounds and the work-area bounds (in WPF DIPs) for the
    /// monitor the window currently overlaps, via Win32 MonitorFromWindow/GetMonitorInfo so
    /// we don't depend on WinForms (which would clash with WPF's global usings) or
    /// <see cref="SystemParameters.WorkArea"/> (which is primary-monitor-only and so can't
    /// drive Taskbar-mode docking on a secondary display). Falls back to the primary screen
    /// bounds until the window has an HWND.
    /// </summary>
    private (System.Windows.Rect Monitor, System.Windows.Rect Work) GetMonitorAndWorkBoundsForWindow()
    {
        var primaryMonitor = new System.Windows.Rect(
            0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        var primaryWork = SystemParameters.WorkArea;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return (primaryMonitor, primaryWork);

        var hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (hMonitor == IntPtr.Zero) return (primaryMonitor, primaryWork);

        var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(hMonitor, ref info)) return (primaryMonitor, primaryWork);

        var scale = GetDpiScale();
        var monitor = new System.Windows.Rect(
            info.rcMonitor.Left / scale.x,
            info.rcMonitor.Top / scale.y,
            (info.rcMonitor.Right - info.rcMonitor.Left) / scale.x,
            (info.rcMonitor.Bottom - info.rcMonitor.Top) / scale.y);
        var work = new System.Windows.Rect(
            info.rcWork.Left / scale.x,
            info.rcWork.Top / scale.y,
            (info.rcWork.Right - info.rcWork.Left) / scale.x,
            (info.rcWork.Bottom - info.rcWork.Top) / scale.y);

        return (monitor, work);
    }

    private (double x, double y) GetDpiScale()
    {
        var m = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice;
        return m.HasValue ? (m.Value.M11, m.Value.M22) : (1.0, 1.0);
    }

    /// <summary>
    /// True when the foreground window covers an entire monitor — a fullscreen game/app, as
    /// opposed to a merely maximized window (which stops at the work area, leaving the taskbar).
    /// Lets the widget step aside for fullscreen apps when "show over fullscreen" is off.
    /// </summary>
    private bool IsForegroundWindowFullscreen()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == new WindowInteropHelper(this).Handle) return false;
        if (!GetWindowRect(fg, out var wr)) return false;

        var hMonitor = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
        if (hMonitor == IntPtr.Zero) return false;

        var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(hMonitor, ref info)) return false;

        var m = info.rcMonitor;
        return wr.Left <= m.Left && wr.Top <= m.Top && wr.Right >= m.Right && wr.Bottom >= m.Bottom;
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            // DragMove() moves both axes and can't be constrained mid-drag, so in Taskbar
            // mode the vertical component it applied is undone here: KeepOnScreen() actively
            // re-forces Top back to the dock position (not merely skipping it) and clamps
            // Left horizontally. In Compact mode it just clamps both axes as before.
            DragMove();
            KeepOnScreen();
            _viewModel.PersistPosition(this.Left, this.Top);
        }
    }

    private void RootBorder_MouseEnter(object sender, MouseEventArgs e)
    {
        _isHovered = true;
        ApplyOpacity();
    }

    private void RootBorder_MouseLeave(object sender, MouseEventArgs e)
    {
        _isHovered = false;
        ApplyOpacity();
    }

    /// <summary>
    /// Empty-state click routes to Settings instead of starting a window drag. Must handle
    /// the event (not just execute the command) because the window-level
    /// Window_MouseLeftButtonDown handler above would otherwise also fire on the same click
    /// and start a DragMove - a click on this surface is a click, not a drag.
    /// </summary>
    private void EmptyState_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;

        _viewModel.OpenSettingsCommand.Execute(null);
        e.Handled = true;
    }

    private void Config_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppConfig.WidgetOpacity)
            or nameof(AppConfig.OpacityEnabled)
            or nameof(AppConfig.HoverOpacity))
        {
            ApplyOpacity();
        }
        else if (e.PropertyName == nameof(AppConfig.WidgetLayoutMode))
        {
            // Swaps SizeToContent/fixed-Height and re-anchors (docks in Taskbar, clamps in
            // Compact) for the newly selected mode.
            ApplyModeBehavior();
        }
    }

    /// <summary>
    /// Re-applies the window behavior when the resolved layout changes - e.g. a Deskband
    /// request that falls back to Taskbar. Both this and the config path are idempotent.
    /// </summary>
    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WidgetViewModel.EffectiveLayoutMode))
        {
            var previous = _lastEffectiveMode;
            _lastEffectiveMode = _viewModel.EffectiveLayoutMode;
            // Deskband reads the primary taskbar's edge; the floating window may never have
            // loaded in that mode, so the resolved orientation must not rely on a stale edge.
            RefreshTaskbarEdge();
            ApplyModeBehavior();
            if (previous == WidgetLayoutMode.Deskband && _lastEffectiveMode == WidgetLayoutMode.Taskbar)
            {
                RestoreDockOffset();
            }
        }
    }

    private void ApplyOpacity()
    {
        var config = _viewModel.Config;
        // Applied to the content only (not RootBorder) so the hover-revealed controls overlay,
        // a sibling of ContentHost, stays fully opaque even while the metrics dim on hover.
        if (!config.OpacityEnabled)
        {
            ContentHost.Opacity = 1.0;
            return;
        }

        ContentHost.Opacity = _isHovered ? config.HoverOpacity : config.WidgetOpacity;
    }
}
