using System;

namespace AiMeter.Windowing;

/// <summary>
/// Guards the tray icon's click handler: clicking the icon while the flyout is open
/// deactivates (and therefore hides) it first, so a click arriving within the guard window of
/// the last hide must not reopen it.
/// </summary>
public static class FlyoutToggle
{
    /// <summary>Default suppression window after the flyout hid itself.</summary>
    public static readonly TimeSpan DefaultGuard = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// True when a click should open the flyout. A missing last-hide timestamp always opens;
    /// otherwise the guard must have fully elapsed.
    /// </summary>
    public static bool ShouldOpen(DateTime? lastHiddenUtc, DateTime nowUtc, TimeSpan? guard = null)
        => lastHiddenUtc is not { } lastHidden || nowUtc - lastHidden >= (guard ?? DefaultGuard);
}
