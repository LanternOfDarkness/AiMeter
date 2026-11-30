using AiMeter.Models;

namespace AiMeter.Managers;

/// <summary>
/// Pure visibility policy for the widget host. Tray-only mode (<c>WidgetVisible = false</c>)
/// hides every on-screen representation regardless of the selected layout.
/// </summary>
public static class WidgetPresentation
{
    public static bool ShouldShowFloating(WidgetLayoutMode effective, bool widgetVisible)
        => widgetVisible && effective != WidgetLayoutMode.Deskband;

    public static bool ShouldAttachDeskband(WidgetLayoutMode effective, bool widgetVisible)
        => widgetVisible && effective == WidgetLayoutMode.Deskband;
}
