namespace AiMeter.Models;

/// <summary>
/// Axis of the metric bars: Horizontal / Vertical force it in every layout mode, Auto follows
/// the taskbar (per-mode, see <c>WidgetViewModel.ResolveBarVertical</c>).
/// </summary>
public enum BarOrientation
{
    Horizontal,
    Vertical,
    Auto
}
