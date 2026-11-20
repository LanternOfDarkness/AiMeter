using AiMeter.Models;

namespace AiMeter.Windowing;

/// <summary>
/// Pure window-position math. Kept free of WPF/Win32 dependencies so it can be unit
/// tested directly; the window supplies the real work-area bounds at call time.
/// </summary>
public static class ScreenMath
{
    /// <summary>Fallback taskbar thickness when the edge can't be measured (auto-hide).</summary>
    public const double DefaultTaskbarThickness = 40;

    /// <summary>Smallest inset counted as the taskbar taking space on an edge.</summary>
    private const double InsetSlack = 0.5;

    /// <summary>
    /// Clamps a window's top-left so it stays within the given work-area bounds,
    /// preferring to keep the top-left corner visible when the window is larger than the
    /// work area.
    /// </summary>
    public static (double Left, double Top) ClampToBounds(
        double left, double top, double width, double height,
        double boundsLeft, double boundsTop, double boundsWidth, double boundsHeight)
    {
        var maxLeft = boundsLeft + Math.Max(0, boundsWidth - width);
        var maxTop = boundsTop + Math.Max(0, boundsHeight - height);

        var clampedLeft = Math.Clamp(left, boundsLeft, Math.Max(boundsLeft, maxLeft));
        var clampedTop = Math.Clamp(top, boundsTop, Math.Max(boundsTop, maxTop));

        return (clampedLeft, clampedTop);
    }

    /// <summary>
    /// Detects which screen edge the taskbar is docked to by comparing the monitor bounds
    /// with the work area. When several sides are inset the largest one wins; ties prefer
    /// bottom, then left, right and top. No inset means an auto-hidden taskbar or none at
    /// all, which falls back to a bottom taskbar.
    /// </summary>
    public static (TaskbarEdge Edge, double Thickness) DetectTaskbarEdge(
        double monitorLeft, double monitorTop, double monitorWidth, double monitorHeight,
        double workLeft, double workTop, double workWidth, double workHeight)
    {
        var leftInset = workLeft - monitorLeft;
        var topInset = workTop - monitorTop;
        var rightInset = (monitorLeft + monitorWidth) - (workLeft + workWidth);
        var bottomInset = (monitorTop + monitorHeight) - (workTop + workHeight);

        var edge = TaskbarEdge.Bottom;
        var thickness = 0d;

        if (bottomInset > InsetSlack && bottomInset > thickness)
        {
            edge = TaskbarEdge.Bottom;
            thickness = bottomInset;
        }

        if (leftInset > InsetSlack && leftInset > thickness)
        {
            edge = TaskbarEdge.Left;
            thickness = leftInset;
        }

        if (rightInset > InsetSlack && rightInset > thickness)
        {
            edge = TaskbarEdge.Right;
            thickness = rightInset;
        }

        if (topInset > InsetSlack && topInset > thickness)
        {
            edge = TaskbarEdge.Top;
            thickness = topInset;
        }

        // Nothing was inset: auto-hidden or no taskbar at all.
        return thickness > InsetSlack
            ? (edge, thickness)
            : (TaskbarEdge.Bottom, DefaultTaskbarThickness);
    }

    /// <summary>
    /// Restricts a docked thickness to a usable range: horizontal taskbars keep at least
    /// 24px, vertical ones between 48 and 120px because users can drag them very wide.
    /// </summary>
    public static double ClampDockThickness(TaskbarEdge edge, double thickness)
        => edge is TaskbarEdge.Left or TaskbarEdge.Right
            ? Math.Clamp(thickness, 48, 120)
            : Math.Max(24, thickness);

    /// <summary>
    /// Positions a window against the given edge: it is pinned across the taskbar and
    /// clamped along it. Callers pass the full monitor bounds, so the window overlaps the
    /// taskbar as the bottom dock always has.
    /// </summary>
    public static (double Left, double Top) DockPosition(
        TaskbarEdge edge, double monitorLeft, double monitorTop, double monitorWidth, double monitorHeight,
        double windowWidth, double windowHeight, double offsetAlongEdge)
    {
        var maxLeft = monitorLeft + Math.Max(0, monitorWidth - windowWidth);
        var maxTop = monitorTop + Math.Max(0, monitorHeight - windowHeight);

        return edge switch
        {
            TaskbarEdge.Top => (
                Math.Clamp(offsetAlongEdge, monitorLeft, maxLeft),
                monitorTop),
            TaskbarEdge.Left => (
                monitorLeft,
                Math.Clamp(offsetAlongEdge, monitorTop, maxTop)),
            TaskbarEdge.Right => (
                monitorLeft + monitorWidth - windowWidth,
                Math.Clamp(offsetAlongEdge, monitorTop, maxTop)),
            _ => (
                Math.Clamp(offsetAlongEdge, monitorLeft, maxLeft),
                monitorTop + monitorHeight - windowHeight)
        };
    }
}
