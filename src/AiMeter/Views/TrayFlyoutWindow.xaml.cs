using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using AiMeter.Interop;
using AiMeter.Managers;
using AiMeter.Models;
using AiMeter.Services;
using AiMeter.ViewModels;
using AiMeter.Windowing;

namespace AiMeter.Views;

public partial class TrayFlyoutWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const double OffscreenPark = -10000;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(nint hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hWnd);

    private readonly TrayFlyoutViewModel _viewModel;
    private readonly SettingsWindow _settingsWindow;
    private readonly UpdateWindow _updateWindow;
    private readonly WidgetHostManager _widgetHost;
    private readonly ISettingsManager _settingsManager;
    private readonly ITaskbarEdgeService _edgeService;
    private readonly OnboardingService _onboardingService;
    private readonly DispatcherTimer _tickTimer;

    private nint _hwnd;
    private Point _anchorPixels;
    private Rect _monitorDip;
    private Rect _workDip;
    private Point _anchorDip;
    private TaskbarEdge? _edge;

    public TrayFlyoutWindow(
        TrayFlyoutViewModel viewModel,
        SettingsWindow settingsWindow,
        UpdateWindow updateWindow,
        WidgetHostManager widgetHost,
        ISettingsManager settingsManager,
        ITaskbarEdgeService edgeService,
        OnboardingService onboardingService)
    {
        InitializeComponent();
        DataContext = viewModel;

        _viewModel = viewModel;
        _settingsWindow = settingsWindow;
        _updateWindow = updateWindow;
        _widgetHost = widgetHost;
        _settingsManager = settingsManager;
        _edgeService = edgeService;
        _onboardingService = onboardingService;

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _tickTimer.Tick += (_, _) => _viewModel.Tick();

        SourceInitialized += OnSourceInitialized;
        SizeChanged += OnSizeChanged;
        _viewModel.NavigationRequested += OnNavigationRequested;
    }

    /// <summary>UTC time of the last hide; the 300 ms reopen guard reads it.</summary>
    public DateTime? LastHiddenUtc { get; private set; }

    /// <summary>Shows the popup anchored to a physical-pixel point and places it beside the taskbar.</summary>
    public void ShowAt(Point anchorPixels)
    {
        _anchorPixels = anchorPixels;

        if (!IsVisible)
        {
            Opacity = 0;
            Left = OffscreenPark;
            Top = OffscreenPark;
            Show();
            UpdateLayout();
        }

        var geometry = MonitorInfo.FromPoint(anchorPixels);
        var scale = geometry.Scale > 0 ? geometry.Scale : 1;
        _monitorDip = ScaleRect(geometry.MonitorRect, scale);
        _workDip = ScaleRect(geometry.WorkRect, scale);
        _anchorDip = new Point(anchorPixels.X / scale, anchorPixels.Y / scale);
        _edge = _edgeService.DetectForMonitor(_monitorDip, _workDip).Edge;

        ApplyPosition();

        Opacity = 1;
        Activate();
        if (!IsActive)
        {
            SetForegroundWindow(_hwnd);
        }

        GearButton.Focus();
        if (!_tickTimer.IsEnabled)
        {
            _tickTimer.Start();
        }
    }

    /// <summary>Hides the singleton popup and records when, for the tray-click reopen guard.</summary>
    public void HideFlyout()
    {
        LastHiddenUtc = DateTime.UtcNow;
        _tickTimer.Stop();
        if (IsVisible)
        {
            Hide();
        }
    }

    private static Rect ScaleRect(Rect rect, double scale)
        => new(rect.X / scale, rect.Y / scale, rect.Width / scale, rect.Height / scale);

    private void ApplyPosition()
    {
        if (_edge is not { } edge)
        {
            return;
        }

        var (left, top) = ScreenMath.FlyoutPosition(
            edge,
            _workDip.X, _workDip.Y, _workDip.Width, _workDip.Height,
            _anchorDip.X, _anchorDip.Y,
            ActualWidth, ActualHeight);

        Left = left;
        Top = top;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;

        // Tool window: the popup never shows in Alt+Tab. Deliberately not NOACTIVATE - it
        // needs focus for Esc and Deactivated.
        var exStyle = GetWindowLong(_hwnd, GWL_EXSTYLE);
        SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);

        WindowEffects.ApplyRoundedCorners(_hwnd);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsVisible)
        {
            ApplyPosition();
        }
    }

    private void OnNavigationRequested(object? sender, TrayFlyoutAction action)
    {
        HideFlyout();

        switch (action)
        {
            case TrayFlyoutAction.OpenSettings:
                if (!_onboardingService.TryActivate())
                {
                    _settingsWindow.ShowOrActivate();
                }
                break;

            case TrayFlyoutAction.OpenUpdate:
                _updateWindow.ShowOrActivate();
                break;

            case TrayFlyoutAction.ToggleWidget:
                if (_settingsManager.Current.WidgetVisible)
                {
                    _widgetHost.HideWidget();
                }
                else
                {
                    _widgetHost.ShowWidget();
                }
                break;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HideFlyout();
            e.Handled = true;
        }
    }

    private void Window_Deactivated(object? sender, EventArgs e) => HideFlyout();

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        // A singleton window must never actually Close() - hide it instead.
        e.Cancel = true;
        HideFlyout();
    }
}
