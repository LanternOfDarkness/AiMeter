using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace AiMeter.Interop;

/// <summary>
/// Removes an already-shown window from Alt+Tab by applying the <c>WS_EX_TOOLWINDOW</c>
/// extended style. <see cref="Window.ShowInTaskbar"/> only removes the taskbar button -
/// a shown window without this style still appears in Alt+Tab, which is why the API
/// clients' off-screen WebView2 host windows showed up there.
/// </summary>
internal static class ToolWindowStyle
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(nint hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(nint hwnd, int index, int value);

    /// <summary>
    /// Applies the tool-window style. The window must already be shown so its HWND exists
    /// (see <see cref="DarkTitleBar.ApplyToHwnd"/> for why the handle is never resolved eagerly).
    /// </summary>
    public static void Apply(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);
    }
}
