using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace AiMeter.Interop;

/// <summary>Monitor bounds and DPI scale, all in physical pixels except the scale factor.</summary>
internal sealed record MonitorGeometry(Rect MonitorRect, Rect WorkRect, double Scale);

/// <summary>
/// Resolves the monitor under a physical-pixel point. The app is PerMonitorV2, so this is the
/// only conversion the popup needs before doing its placement math in DIPs.
/// </summary>
internal static class MonitorInfo
{
    private const uint MONITOR_DEFAULTTOPRIMARY = 1;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int MDT_EFFECTIVE_DPI = 0;
    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(nint hMonitor, ref MONITORINFO lpmi);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    /// <summary>
    /// The nearest monitor's bounds plus its effective scale (dpi / 96). Falls back to the
    /// primary monitor at scale 1 when the monitor APIs are unavailable or fail.
    /// </summary>
    public static MonitorGeometry FromPoint(Point physicalPoint)
    {
        try
        {
            var point = new POINT
            {
                X = (int)Math.Round(physicalPoint.X),
                Y = (int)Math.Round(physicalPoint.Y),
            };

            var monitor = MonitorFromPoint(point, MONITOR_DEFAULTTONEAREST);
            if (TryGetGeometry(monitor, out var geometry))
            {
                return geometry with { Scale = ReadScale(monitor) };
            }
        }
        catch (Exception)
        {
            // Fall through to the primary-monitor fallback below.
        }

        return PrimaryFallback();
    }

    private static MonitorGeometry PrimaryFallback()
    {
        try
        {
            var primary = MonitorFromPoint(default, MONITOR_DEFAULTTOPRIMARY);
            if (TryGetGeometry(primary, out var geometry))
            {
                return geometry;
            }

            var width = Math.Max(0, GetSystemMetrics(SM_CXSCREEN));
            var height = Math.Max(0, GetSystemMetrics(SM_CYSCREEN));
            var bounds = new Rect(0, 0, width, height);
            return new MonitorGeometry(bounds, bounds, 1);
        }
        catch (Exception)
        {
            var empty = new Rect(0, 0, 0, 0);
            return new MonitorGeometry(empty, empty, 1);
        }
    }

    private static bool TryGetGeometry(nint monitor, out MonitorGeometry geometry)
    {
        if (monitor != 0)
        {
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfoW(monitor, ref info))
            {
                geometry = new MonitorGeometry(ToRect(info.rcMonitor), ToRect(info.rcWork), 1);
                return true;
            }
        }

        geometry = null!;
        return false;
    }

    private static double ReadScale(nint monitor)
    {
        if (GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, out var dpiX, out _) == 0 && dpiX > 0)
        {
            return dpiX / 96.0;
        }

        return 1;
    }

    private static Rect ToRect(RECT rect)
        => new(rect.Left, rect.Top, Math.Max(0, rect.Right - rect.Left), Math.Max(0, rect.Bottom - rect.Top));
}
