using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace AiMeter.Interop;

/// <summary>
/// Brings a shown window to the foreground even when the process lacks foreground rights,
/// e.g. on the first launch after autostart or a scripted start. Plain
/// <see cref="Window.Activate"/> is denied in that state and the window stays behind
/// whatever is in front, so this escalates to <see cref="SetForegroundWindow"/> and then
/// to a topmost round-trip, which Windows cannot deny.
/// </summary>
internal static class ForegroundWindow
{
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hWnd);

    /// <summary>Call after <see cref="Window.Show"/>; the window must already have an HWND.</summary>
    public static void BringToForeground(Window window)
    {
        window.Activate();
        if (window.IsActive) return;

        SetForegroundWindow(new WindowInteropHelper(window).Handle);
        if (window.IsActive) return;

        // Last resort: raising the window above everything and dropping the flag keeps it
        // in normal z-order afterwards, but in front of the previously foreground window.
        window.Topmost = true;
        window.Topmost = false;
        window.Activate();
    }
}
