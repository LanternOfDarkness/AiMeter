using System;
using System.Runtime.InteropServices;

namespace AiMeter.Interop;

/// <summary>Best-effort DWM window styling beyond the title bar.</summary>
internal static class WindowEffects
{
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int pvAttribute, int cbAttribute);

    /// <summary>
    /// Asks DWM for rounded corners (Windows 11). Returns false on older Windows or any
    /// failure; square corners are the only degradation, so callers may ignore the result.
    /// </summary>
    public static bool ApplyRoundedCorners(nint hwnd)
    {
        try
        {
            var preference = DWMWCP_ROUND;
            return DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int)) == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
