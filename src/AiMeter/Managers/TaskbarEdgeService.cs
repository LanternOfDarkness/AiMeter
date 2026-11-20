using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using AiMeter.Models;
using AiMeter.Windowing;

namespace AiMeter.Managers;

/// <summary>
/// Reads the primary taskbar edge from the shell and watches for work-area, display and
/// Explorer changes through a hidden top-level window. It deliberately is not message-only:
/// message-only windows do not receive the <c>WM_SETTINGCHANGE</c>, <c>WM_DISPLAYCHANGE</c> and
/// <c>TaskbarCreated</c> broadcasts this watcher depends on.
/// </summary>
public sealed class TaskbarEdgeService : ITaskbarEdgeService, IDisposable
{
    private const uint ABM_GETTASKBARPOS = 5;
    private const uint ABE_LEFT = 0;
    private const uint ABE_TOP = 1;
    private const uint ABE_RIGHT = 2;
    private const uint ABE_BOTTOM = 3;

    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint WM_DISPLAYCHANGE = 0x007E;
    private const uint WM_DPICHANGED = 0x02E0;
    private const nint SPI_SETWORKAREA = 0x002F;

    private const uint MONITOR_DEFAULTTOPRIMARY = 1;
    private const int MDT_EFFECTIVE_DPI = 0;

    private const int GWLP_WNDPROC = -4;

    private static readonly (TaskbarEdge Edge, double Thickness) Fallback =
        (TaskbarEdge.Bottom, ScreenMath.DefaultTaskbarThickness);

    private readonly Dispatcher _dispatcher;
    private readonly uint _taskbarCreatedMessage;
    private readonly nint _window;
    private readonly nint _previousWndProc;

    private WndProcDelegate? _wndProc;
    private TaskbarEdge _primaryEdge;
    private double _primaryThickness;
    private bool _disposed;

    public TaskbarEdgeService()
    {
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        if (!TryQueryPrimary(out var edge, out var thickness))
            (edge, thickness) = Fallback;
        (_primaryEdge, _primaryThickness) = (edge, thickness);

        try
        {
            _taskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");
            _wndProc = WndProc;

            _window = CreateWindowEx(0, "STATIC", "AiMeterTaskbarEdge", 0,
                0, 0, 0, 0, 0, 0, 0, 0);

            if (_window != 0)
                _previousWndProc = SetWindowLongPtr(_window, GWLP_WNDPROC,
                    Marshal.GetFunctionPointerForDelegate(_wndProc));
        }
        catch
        {
            // The service still answers queries without change notifications.
        }
    }

    public TaskbarEdge PrimaryEdge => ReadPrimary().Edge;

    public event EventHandler? Changed;

    public (TaskbarEdge Edge, double Thickness) DetectForMonitor(Rect monitor, Rect work)
    {
        if (Math.Abs(monitor.X) < 0.5 && Math.Abs(monitor.Y) < 0.5)
            return ReadPrimary();

        var (edge, thickness) = ScreenMath.DetectTaskbarEdge(
            monitor.Left, monitor.Top, monitor.Width, monitor.Height,
            work.Left, work.Top, work.Width, work.Height);

        return (edge, ScreenMath.ClampDockThickness(edge, thickness));
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_window != 0)
            DestroyWindow(_window);

        _wndProc = null;
    }

    /// <summary>
    /// The last known primary reading: a fresh shell query when it succeeds, otherwise the
    /// cached values (a transient shell failure must not fabricate a Bottom dock).
    /// </summary>
    private (TaskbarEdge Edge, double Thickness) ReadPrimary() =>
        TryQueryPrimary(out var edge, out var thickness)
            ? (edge, thickness)
            : (_primaryEdge, _primaryThickness);

    private static bool TryQueryPrimary(out TaskbarEdge edge, out double thickness)
    {
        edge = TaskbarEdge.Bottom;
        thickness = ScreenMath.DefaultTaskbarThickness;

        try
        {
            var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
            if (SHAppBarMessage(ABM_GETTASKBARPOS, ref data) == 0)
                return false;

            var parsed = data.uEdge switch
            {
                ABE_LEFT => TaskbarEdge.Left,
                ABE_TOP => TaskbarEdge.Top,
                ABE_RIGHT => TaskbarEdge.Right,
                ABE_BOTTOM => TaskbarEdge.Bottom,
                _ => (TaskbarEdge?)null
            };

            if (parsed is null)
                return false;

            var pixels = parsed is TaskbarEdge.Left or TaskbarEdge.Right
                ? data.rc.Right - data.rc.Left
                : data.rc.Bottom - data.rc.Top;

            var dpi = 96u;
            var hmon = MonitorFromRect(ref data.rc, MONITOR_DEFAULTTOPRIMARY);
            if (hmon != 0 && GetDpiForMonitor(hmon, MDT_EFFECTIVE_DPI, out var dpiX, out _) == 0 && dpiX != 0)
                dpi = dpiX;
            var scale = dpi / 96.0;

            edge = parsed.Value;
            thickness = ScreenMath.ClampDockThickness(parsed.Value, pixels / scale);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if ((msg == WM_SETTINGCHANGE && wParam == SPI_SETWORKAREA)
            || msg == WM_DISPLAYCHANGE
            || msg == WM_DPICHANGED
            || (_taskbarCreatedMessage != 0 && msg == _taskbarCreatedMessage))
        {
            _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Recheck));
        }

        return _previousWndProc != 0
            ? CallWindowProc(_previousWndProc, hWnd, msg, wParam, lParam)
            : DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void Recheck()
    {
        if (_disposed)
            return;

        if (!TryQueryPrimary(out var edge, out var thickness))
            return;

        if (edge == _primaryEdge && Math.Abs(thickness - _primaryThickness) < 0.01)
            return;

        _primaryEdge = edge;
        _primaryThickness = thickness;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private delegate nint WndProcDelegate(nint hWnd, uint msg, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public nint hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public nint lParam;
    }

    [DllImport("shell32.dll", SetLastError = true)]
    private static extern nint SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromRect(ref RECT lprc, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(uint dwExStyle, string lpClassName, string lpWindowName,
        uint dwStyle, int x, int y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance,
        nint lpParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong);

    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
    private static extern nint CallWindowProc(nint lpPrevWndFunc, nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static extern nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint hWnd);
}
