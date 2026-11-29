# Tray flyout: quick status on a single click — plan

**Date:** 2026-11-20
**Status:** Proposed, not started
**Out of scope:** light theme (the app is dark-only today); editing anything from the flyout
other than refresh; a flyout for the Deskband itself.

## Overview

A single left click on the tray icon opens a small, borderless, rounded window anchored to the
tray, in the style of the Windows 11 quick-settings and volume flyouts. It shows the current
usage at a glance and has an **Open settings** button. It closes when it loses focus, on Esc,
or on a second click on the icon.

## Where things stand

- `App.xaml` defines the `TaskbarIcon` with `NoLeftClickDelay="True"`,
  `LeftClickCommand="{Binding ShowWidgetCommand}"` and
  `DoubleClickCommand="{Binding ShowSettingsCommand}"`. With no click delay, a double click
  already fires the left-click command first.
- `TrayViewModel` owns tray commands: `ShowWidget`, `ShowSettings`, `ShowUpdate`,
  `CheckForUpdates`, `Exit`, plus `HasAvailableUpdate` / `AvailableUpdateText`.
- Everything the flyout needs already exists: `IProviderManager.Metrics` (selected metrics,
  with `DisplayName`, `RemainingPercentage`, `ValueText`, `ResetTime`, `IsStale`,
  `LastUpdatedUtc`, `CustomColor`), `HasFetchedOnce`, `RefreshAsync()`;
  `WidgetViewModel.IsEmptyState`; converters in `Styles/WidgetStyles.xaml`
  (`MetricBarColorConverter`, `ResetTimeConverter`, `StaleAgeConverter`,
  `PercentageToWidthConverter`); `ITaskbarEdgeService.DetectForMonitor`; `ScreenMath`.
- `Interop/DarkTitleBar.cs` already calls DWM; it is the natural place to add the corner and
  backdrop attributes.

## Decisions

| # | Decision |
|---|----------|
| D1 | Left click toggles the flyout. Right click keeps the existing context menu (Show widget, Settings, Check for updates, Exit). |
| D2 | Drop `DoubleClickCommand`. With `NoLeftClickDelay` a double click would open the flyout and Settings together; the flyout's button replaces it. |
| D3 | "Show widget" moves from left click to the flyout footer and stays in the context menu. |
| D4 | The flyout is a real `Window`, not H.NotifyIcon's `TrayPopup`. A `Popup` has focus and DPI problems and cannot get the DWM backdrop. |
| D5 | Look: Win11 rounded corners (`DWMWCP_ROUND`) and the acrylic transient backdrop (`DWMSBT_TRANSIENTWINDOW`). If transparency effects are off or the DWM call fails, fall back to the solid `#1C1C1E` used by Settings. The app requires 24H2, so both attributes are available. |
| D6 | The flyout always shows numbers (% and reset), even when `ShowNumericValues` is off for the widget: it is the detail view. |
| D7 | Singleton window, hidden rather than closed (same pattern as `SettingsWindow`). |
| D8 | Account status: show only warnings (an account with a `StatusNote`), not a status line for every provider (confirmed 2026-11-20). |

## Layout

Width 340 DIP, height sized to content, max 480 DIP with the metric list scrolling.

```
┌──────────────────────────────────────┐
│ AiMeter                    ⟳         │  header: title, refresh button
│ Updated 2 min ago                    │  or "Offline · data from 14:05" (amber)
├──────────────────────────────────────┤
│ Claude 5h        ███████░░░  68%     │
│                  resets in 2 h 10 m  │
│ Claude week      ██░░░░░░░░  21%  ⚠  │  stale marker + tooltip, as in the widget
│ OpenCode Go      █████████░  92%     │
├──────────────────────────────────────┤
│ ● Update to v2.2.0 available     →   │  only when HasAvailableUpdate
├──────────────────────────────────────┤
│ Show widget            [Open settings]│  footer; "Show widget" hidden in Deskband
└──────────────────────────────────────┘
```

States:

- **Loading** (`!HasFetchedOnce`): three skeleton rows, same as the widget skeleton.
- **Not signed in** (`IsEmptyState`): one line "You're not signed in to any service" and a
  primary **Sign in** button that opens Settings (after the onboarding plan lands, it opens
  the onboarding Sign-in step instead).
- **Signed in, no metrics selected**: "All bars are hidden" and a link to Settings → Metrics.
- **Account warning**: an account with a `StatusNote` (e.g. no subscription) shows one amber
  line under the header with the note.

## Steps

### 1. DWM helpers — `Interop/WindowEffects.cs` (new)

- `ApplyRoundedCorners(IntPtr hwnd)` → `DwmSetWindowAttribute(DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2)`.
- `TryApplyAcrylic(HwndSource source)` → set `source.CompositionTarget.BackgroundColor` to
  transparent, `DwmExtendFrameIntoClientArea(-1)`, then
  `DWMWA_SYSTEMBACKDROP_TYPE = 38` with `DWMSBT_TRANSIENTWINDOW = 3`; also
  `DWMWA_USE_IMMERSIVE_DARK_MODE`. Returns false on any HRESULT failure.
- `IsTransparencyEnabled()` reads
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency`.
- Move the existing dark-title-bar call here or have `DarkTitleBar` call into it; keep one
  P/Invoke declaration of `DwmSetWindowAttribute`.

### 2. Placement math — `Windowing/ScreenMath.cs`

Add a pure function so it can be unit-tested:

```csharp
public static (double Left, double Top) FlyoutPosition(
    TaskbarEdge edge, Rect work, Point anchor, Size size, double margin = 12);
```

- Bottom: right edge aligned to `anchor.X + size.Width/2`, clamped into `work`; bottom =
  `work.Bottom - margin`.
- Top: same horizontally; top = `work.Top + margin`.
- Left / Right: vertically centred on `anchor.Y`, clamped; horizontally `margin` inside the
  work area on the taskbar side.

The anchor is the cursor position at click time (`GetCursorPos`), which is on the icon
whether it sits in the visible tray or the overflow panel. Monitor and work area come from
`MonitorFromPoint` + `GetMonitorInfo`; the edge from `ITaskbarEdgeService.DetectForMonitor`.
Compute in device pixels and convert with the target monitor's DPI so mixed-DPI setups place
the window correctly (set the position after `SourceInitialized`, as `WidgetWindow` does).

### 3. View model — `ViewModels/TrayFlyoutViewModel.cs` (new)

- Exposes `Metrics` (the same `IProviderManager.Metrics` collection), `HasFetchedOnce`,
  `IsEmptyState`, `HasNoVisibleMetrics`, `AccountWarning` (first non-null `StatusNote`).
- `UpdatedText`: "Updated just now / N min ago" from the newest `LastUpdatedUtc`; when any
  metric `IsStale`, "Offline · data from HH:mm". Re-evaluated on a 30 s timer while visible
  only (start on show, stop on hide).
- `RefreshCommand` (`AsyncRelayCommand` → `RefreshAsync`); the button binds `IsEnabled` to
  `!RefreshCommand.IsRunning` and spins its glyph while running.
- `OpenSettingsCommand`: hide the flyout, then `SettingsWindow.ShowOrActivate()`.
- `ShowWidgetCommand`: hide, then `WidgetHostManager.ShowWidget()`. `CanShowWidget` is false
  in Deskband mode.
- `HasAvailableUpdate`, `AvailableUpdateText`, `ShowUpdateCommand`, relayed from
  `IUpdateManager.StateChanged` through `IUiDispatcher` exactly as `TrayViewModel` does.
- Extract the empty-state rule from `WidgetViewModel.IsEmptyState` into one shared place
  (e.g. a static on `WidgetViewModel` or a tiny `SessionState` helper) so the two never drift.

### 4. Window — `Views/TrayFlyoutWindow.xaml(.cs)` (new)

- `WindowStyle="None"`, `ResizeMode="NoResize"`, `ShowInTaskbar="False"`, `Topmost="True"`,
  `SizeToContent="Height"`, `Width="340"`; add `WS_EX_TOOLWINDOW` so it never appears in
  Alt+Tab (same approach as `WidgetWindow`).
- On `SourceInitialized`: rounded corners, then acrylic if `IsTransparencyEnabled()` and
  `TryApplyAcrylic` succeed; otherwise set the solid background. A 1 px `#33FFFFFF` border
  keeps the edge visible on dark wallpapers.
- Metric row template: a new `FlyoutMetricRow` `DataTemplate` in `WidgetStyles.xaml` built
  from the same converters as `CompactMetricRow` (bar colour, width, reset text, stale
  marker). Do not reuse `CompactMetricRow` directly: it is pinned to the widget's font and
  bar-width settings.
- Font: Segoe UI Variable for text, the widget's monospaced font for the numbers so columns
  line up.
- `ShowAt(Point anchor)`: compute placement, `Show()`, `Activate()`, focus the settings
  button. Entry animation: 8 px slide from the taskbar side plus fade, 150 ms, skipped when
  `SystemParameters.ClientAreaAnimation` is false.
- Close triggers: `Deactivated`, Esc, a footer action. All call `Hide()`; `Closing` is
  cancelled and converted to `Hide()`.

### 5. Tray wiring

- `App.xaml`: `LeftClickCommand="{Binding ToggleFlyoutCommand}"`, remove
  `DoubleClickCommand`.
- `TrayViewModel.ToggleFlyout`: if visible → hide. If it was hidden by `Deactivated` less than
  300 ms ago, do nothing: clicking the icon deactivates the flyout first, so without this
  guard a click meant to close it would reopen it. Keep the rule in a pure, testable helper
  `FlyoutToggle.ShouldOpen(DateTime? lastHiddenUtc, DateTime nowUtc)`.
- Register `TrayFlyoutViewModel` and `TrayFlyoutWindow` as singletons in `App.xaml.cs`.

### 6. Docs

README (tray section), `docs/design.md` (tray interaction), `CHANGELOG.md` Unreleased, and a
new `docs/tray-flyout.png` screenshot for the site.

## Tests

- `ScreenMathTests`: `FlyoutPosition` for each edge, anchor near both ends of the work area
  (clamping), and a flyout taller than the work area.
- `FlyoutToggleTests`: reopen suppressed within 300 ms of a deactivate-hide, allowed after.
- `TrayFlyoutViewModelTests`: `UpdatedText` (fresh, minutes, stale/offline), empty state,
  no-visible-metrics state, update pill visibility, `CanShowWidget` false in Deskband.

## Manual checks

- Click the icon with the taskbar at the bottom, then left, right and top: the flyout sits
  next to the tray and inside the work area.
- Icon in the overflow (^) panel: the flyout opens next to the overflow panel.
- Second click on the icon closes it; clicking elsewhere closes it; Esc closes it.
- Transparency effects on → acrylic; off → solid dark background; both have rounded corners.
- 100 % and 150 % DPI monitors side by side: correct position and crisp text on each.
- Not signed in, loading, stale/offline, update available: each state renders as drawn above.
- Alt+Tab never shows the flyout.
- Double click on the icon no longer opens Settings on top of the flyout.

## Order

Independent of the other two plans in this batch. If the onboarding plan lands first, the
**Sign in** button should open the onboarding Sign-in step instead of Settings.
