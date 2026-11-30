# Vertical Taskbar layout (taskbar on the left or right) — plan

**Date:** 2026-11-20
**Status:** Implemented 2026-11-20 — commits `90d1321`, `fb44558`, `7b6af15`, `5fbc7bd`,
`daea37e`, `2d508ca`, `1788a59`, `0149817`, `db56325`. Manual taskbar-edge checks are not done;
their still-valid rows are consolidated in [0014](0014-vertical-bars.md).
**Out of scope:** a dedicated top-edge layout (Top reuses the bottom layout, flipped); a manual dock-edge override setting

## Implementation status (2026-11-20)

- **Delivered:** `TaskbarEdge`; `ScreenMath.DetectTaskbarEdge`/`ClampDockThickness`/`DockPosition`
  (pure, tested); `ITaskbarEdgeService`/`TaskbarEdgeService` (hidden top-level watcher window,
  `ABM_GETTASKBARPOS`, `WM_SETTINGCHANGE`/`SPI_SETWORKAREA`, `WM_DISPLAYCHANGE`, `TaskbarCreated`,
  last-known-edge fallback on a failed query); `AppConfig.TaskbarDockTop` and
  `WidgetViewModel.ResolvePersistedPosition` (one saved field per mode/edge axis);
  `WidgetViewModel.EffectiveLayoutMode` as the layout actually in force; vertical sizing and
  docking in `WidgetWindow` plus `RestoreDockOffset` on an axis flip; the `TaskbarMetricRow`
  template, vertical skeleton, per-edge corner/margin triggers, stacked hover pill and the 64px
  countdown gate (`WidthAtLeastConverter`); Deskband 10 s attach timeout with a session Taskbar
  fallback, primary-edge gate, `Changed` re-evaluation, and the Settings hint/disable.
- **Verified:** `dotnet build AiMeter.slnx -c Release` succeeded (0 errors; 3 pre-existing
  nullable warnings in test files); `dotnet test tests/AiMeter.Tests -c Release` passed
  (278 tests, 0 failed); the app starts and stays up with an isolated `%APPDATA%` (DI, hidden
  watcher window and XAML parse all exercised). Three review rounds: round 1 fixed the watcher
  window (message-only windows miss the broadcasts), the live primary read, a config rewrite,
  the work-area axis-flip path and stale initial centring (`1788a59`); round 2 replaced the
  config rewrite with the effective-mode channel and unified the switch-flag drain (`0149817`);
  round 3 published the Taskbar fallback before showing the widget (`db56325`).
- **Not done:** the manual checks below — Windows 10 left/right/top taskbars at 100%/150% DPI,
  a very wide vertical taskbar, Windows 11 with ExplorerPatcher/StartAllBack/Windhawk,
  ExplorerPatcher/StartAllBack at the bottom in Deskband mode, live taskbar moves, a secondary
  monitor, an auto-hiding taskbar, Explorer restart, and the 1/4/8-metric hover check. No visual
  verification of the vertical layout was possible in this environment.

## Overview

Taskbar mode assumes the taskbar is at the bottom of the screen. When it is on the left, the
widget measures the wrong edge, falls back to a 40px height, and docks to the bottom edge,
where there is no taskbar. This plan makes Taskbar mode detect the taskbar's edge and switch
to a vertical layout: one row per metric, stacked top to bottom, as wide as the taskbar
(within limits).

Taskbar mode picks the layout itself, so there is no new mode for the user to choose. Left
and right are mirror images, so both are covered. Top uses the bottom layout flipped; the
edge detection covers all four edges at no extra cost.

## Where things stand

- **Taskbar mode** (`Views/WidgetWindow.xaml.cs`) only handles a bottom taskbar.
  `GetTaskbarHeight()` measures `monitor.Bottom - work.Bottom`, so a left taskbar falls back
  to `DefaultTaskbarHeight` (40px). `KeepOnScreen()` then docks the widget to the bottom edge.
- **Layout**: the `TaskbarMetricColumn` template in `Styles/WidgetStyles.xaml` draws narrow
  28px columns in a horizontal `StackPanel`. A vertical taskbar needs rows stacked top to
  bottom instead.
- **Saved position**: `WidgetViewModel.PersistPosition` saves `WidgetLeft` as the only
  Taskbar-mode setting. With a vertical dock, the position that matters is `Top`.
- **Mode switching**: `WidgetHostManager` re-runs `ApplyMode()` only when
  `AppConfig.WidgetLayoutMode` changes. Nothing in it reacts to the taskbar moving.
- **Hover controls**: the pill in `WidgetWindow.xaml` is `Collapsed` until hover and is a grid
  sibling of the content, so it takes part in measuring. Horizontal Taskbar mode is protected
  only by `MaxHeight`.
- **Testability**: `WidgetViewModel` takes a concrete `SettingsWindow`, so it can't be built
  in a unit test. Existing tests only call the static `NextLayoutMode`.
- **Deskband**: `IsDeskbandSupported` requires build 26100, so Deskband is Windows 11 only,
  where the stock taskbar is always at the bottom. A non-bottom taskbar there comes from
  a shell replacement (ExplorerPatcher, StartAllBack) or a Windhawk mod. Windhawk's
  taskbar-position mods patch the stock XAML taskbar, so the library may still attach and
  put horizontal content inside a vertical taskbar. ExplorerPatcher and StartAllBack can also
  sit at the bottom, where an edge check passes but the library may still fail to attach.
  The 1.4.2 DLL has no taskbar-edge API; its only orientation code
  (`GetCurrentOrientation`, `dmDisplayOrientation`) is for display rotation.

## Steps

### 1. Edge detection (pure, testable)

- Add a `TaskbarEdge { Bottom, Top, Left, Right }` enum in `Models/`.
- Add `ScreenMath.DetectTaskbarEdge(monitor, work)` to `Windowing/ScreenMath.cs`. It returns
  `(Edge, Thickness)` by checking which sides of the work area are inset from the monitor
  bounds:
  - One inset side: that edge.
  - Several inset sides (other appbars): the largest inset wins; on a tie, prefer Bottom,
    then Left, Right, Top.
  - No inset (auto-hide, or a monitor without a taskbar): `Bottom` with the default thickness.
- Add `ScreenMath.ClampDockThickness(edge, thickness)`. Horizontal edges keep today's
  `Math.Max(24, thickness)`. Vertical edges clamp to a minimum of about 48px and a maximum of
  about 120px, because users can drag a vertical taskbar very wide.
- Add `ScreenMath.DockPosition(edge, monitor, windowSize, offsetAlongEdge)`. It returns
  `(Left, Top)`: it pins the axis across the taskbar and clamps the axis along it. This
  replaces the inline math in `KeepOnScreen()`.

### 2. Shared edge service

- Add `ITaskbarEdgeService` / `TaskbarEdgeService` in `Managers/`, registered as a singleton.
  It exposes:
  - `PrimaryEdge`: from `SHAppBarMessage(ABM_GETTASKBARPOS)`, which returns `uEdge`
    directly and also works when the taskbar auto-hides. Its rectangle is in physical
    pixels; convert it with the same DPI scale `GetMonitorAndWorkBoundsForWindow` uses.
  - `DetectForMonitor(monitor, work)`: wraps `ScreenMath.DetectTaskbarEdge` for the floating
    window's own monitor. On the primary monitor, prefer `PrimaryEdge`.
  - A `Changed` event.
- The service owns a hidden message-only window (or hooks the floating window's existing
  `WndProc`) and re-checks on:
  - `WM_SETTINGCHANGE` with `wParam == SPI_SETWORKAREA` only, because the message also fires
    for theme and other changes.
  - `WM_DISPLAYCHANGE`.
  - The registered `TaskbarCreated` message (Explorer restart), since the edge can change
    across a restart.
  - Re-check through `Dispatcher.BeginInvoke`, as the existing work-area handler does, so the
    new work area is in place. Raise `Changed` only when the edge or thickness actually
    changes.
- The service has to keep running in Deskband mode, when the floating window is hidden.
- Subscribers:
  - `WidgetWindow` (step 4) for docking and layout.
  - `WidgetHostManager` (step 7) to switch between Deskband and Taskbar.
  - `SettingsViewModel` (step 7) to enable or disable the Deskband option.

### 3. Expose the edge to the widget UI

- Add `TaskbarEdge` and `IsVerticalTaskbar` as observable, non-persisted properties on
  `WidgetViewModel`. `WidgetWindow` sets them from the service for its own monitor.
- `ApplyModeBehavior()` keeps running on `SystemParameters.WorkArea` changes and now also
  runs on the service's `Changed` event. The `WorkArea` event only covers the primary
  monitor, and today moving the taskbar on a secondary monitor triggers neither.

### 4. Window sizing and docking (`Views/WidgetWindow.xaml.cs`)

- `ApplyModeBehavior()`:
  - Horizontal edges keep today's logic: `SizeToContent.Width`,
    `Height = MaxHeight = thickness`. Clear `Width`/`MaxWidth` left over from a vertical dock.
  - Vertical edges use `SizeToContent.Height`, `Width = MaxWidth = thickness` (clamped, see
    step 1), and clear `Height`/`MaxHeight`. `MaxWidth` stops the content from widening the
    window, the reverse of today's `MaxHeight` fix.
  - The Compact branch clears `Width`/`MaxWidth` as well as `Height`/`MaxHeight`.
- `KeepOnScreen()`:
  - Left: `Left = monitor.Left`. Right: `Left = monitor.Right - ActualWidth`. In both cases
    `Top` is clamped.
  - Top: `Top = monitor.Top`.
  - All four go through `DockPosition`.
- `ApplyInitialPosition()`: on a vertical edge, restore `TaskbarDockTop`, or center
  vertically in the work area.
- Edge change at runtime: `ApplyInitialPosition()` only runs once (`_positionApplied`), so add
  a `RestoreDockOffset()` path that runs when the edge changes between horizontal and
  vertical. It restores the saved value for the new axis (`WidgetLeft` or `TaskbarDockTop`),
  or centers along the edge if none is saved. No saved value is dropped: each axis keeps its
  own. Left ↔ Right and Bottom ↔ Top keep the current offset.
- `Window_MouseLeftButtonDown`: no change. `DragMove()` followed by `KeepOnScreen()` already
  snaps the cross-axis back.

### 5. Saving the position

- Add `AppConfig.TaskbarDockTop` (`double?`) for the vertical dock offset.
- Extract the decision into a pure static method, in the same style as `NextLayoutMode`:
  `WidgetViewModel.ResolvePersistedPosition(mode, edge, left, top)` returns which of
  `WidgetLeft`, `WidgetTop` and `TaskbarDockTop` to write.
  - Taskbar mode, vertical edge: `TaskbarDockTop` only.
  - Taskbar mode, horizontal edge: `WidgetLeft` only (today's behavior).
  - Compact: `WidgetLeft` and `WidgetTop` (unchanged).
- `PersistPosition` applies the result and saves.

### 6. Vertical template and XAML

- Add a `TaskbarMetricRow` DataTemplate to `Styles/WidgetStyles.xaml`. It uses the same
  bindings, tooltip, stale handling, money metrics and `ShowNumericValues` visibility as the
  column template, rotated:

  ```
  ┌──────────────┐   width = taskbar thickness, clamped to ~48–120px
  │ 5h   ·  3.3h │   code (left) · reset countdown (right) · stale dot
  │ ██████░░ 72  │   fill: left-anchored ScaleX (not ScaleY), % overlaid
  │ ▔▔▔▔         │   time sliver along the bottom edge (ScaleX)
  └──────────────┘   ~28px per metric
  ```

  Don't rotate the existing template with a `LayoutTransform`, because that turns the text
  sideways.
- Narrow widths: with the monospaced font, `5h · 3.3h` is about 8 characters, roughly 50px at
  11pt, before padding and the stale dot. Below about 64px of usable width, hide the reset
  countdown in the header row (it stays in the tooltip) and keep the code, the stale dot and
  the percentage. Use a width-based converter or trigger, not truncation, so nothing is cut
  off mid-word.
- In `Views/WidgetWindow.xaml`, in the Taskbar-mode grid:
  - A Style on the `ItemsControl` with a `DataTrigger` on `IsVerticalTaskbar` swaps
    `ItemTemplate` to the row template and `ItemsPanel` to a vertical `StackPanel`.
  - The skeleton gets a vertical variant with placeholder rows, so `SizeToContent.Height`
    doesn't collapse the window.
  - The empty-state lock glyph doesn't change.
- `RootBorderStyle` gets a trigger per edge, using a `MultiDataTrigger` on mode and edge:
  - Left: `CornerRadius="0,6,6,0"`, `Margin="0,0,1,0"`.
  - Right: `CornerRadius="6,0,0,6"`, `Margin="1,0,0,0"`.
  - Top: `CornerRadius="0,0,6,6"`, `Margin="0,0,0,1"`.
- Hover controls pill:
  - With a vertical edge, stack the four buttons vertically. Laid out horizontally, four
    16px buttons take about 70px, which doesn't fit a 48px taskbar.
  - The stacked pill is about 80px tall, taller than one or two metric rows (28–56px).
    Because the pill takes part in measuring, showing it on hover would make the window
    taller, fire `SizeChanged` → `KeepOnScreen()`, and make the layout jump or the hover
    flicker. Set the window's `MinHeight` to the pill's height in vertical Taskbar mode,
    or move the pill into a `Popup` so it doesn't affect layout. Prefer `MinHeight`
    (simpler, no topmost or z-order issues with a separate popup window).

### 7. Deskband fallback (`Managers/WidgetHostManager.cs`)

- Attach timeout (required): wrap `AttachWhenLayoutReadyAsync` / `PrepareAsync` in a
  timeout, the same pattern as the recent webview start fix. On timeout or exception, dispose
  the deskband host and fall back to Taskbar for the session. This is the main guard against
  shell replacements and works regardless of edge. ExplorerPatcher and StartAllBack can sit
  at the bottom, where an edge check passes.
- Edge check (fast early filter): extend `EffectiveMode()` so that if Deskband is selected
  but `ITaskbarEdgeService.PrimaryEdge` isn't `Bottom`, it falls back to Taskbar. It uses the
  **primary** edge, because Deskband always attaches to the primary taskbar, whatever monitor
  the floating window is on. This also covers Windhawk mods, where the library might attach
  to a non-bottom taskbar and put horizontal content inside it.
- Subscribe to the service's `Changed` event and call `ApplyMode()`. This also covers the
  reverse case: when the taskbar moves back to the bottom, the app returns to Deskband
  automatically.
- Settings window: `SettingsViewModel` reads the service and disables the Deskband option
  with "Requires the taskbar at the bottom of the screen". It updates on `Changed`.
- `NextLayoutMode` skips Deskband in that case too. Its `deskbandSupported` input becomes
  "supported OS and primary edge is Bottom".

### 8. Compact mode

No layout change needed. Its default anchor uses the work area, so it already avoids a left
taskbar. Only the `Width`/`MaxWidth` clearing from step 4 applies.

## Tests

- `ScreenMathTests`:
  - `DetectTaskbarEdge` for all four edges, auto-hide (no inset), several insets (largest
    wins, tie order), and a secondary monitor with a negative origin.
  - `ClampDockThickness` for horizontal and vertical edges, including a very wide vertical
    taskbar.
  - `DockPosition` for pinning and clamping on each edge.
- `WidgetLayoutModeTests`: Deskband is skipped when the primary edge isn't `Bottom`.
- `ResolvePersistedPosition` tests (pure static, no VM construction): vertical edge writes
  only `TaskbarDockTop`; horizontal edge writes only `WidgetLeft`; Compact writes
  `WidgetLeft` and `WidgetTop`.

## Manual checks

- Windows 10 with the taskbar on the left and right, at 100% and 150% DPI.
- Windows 10 with a vertical taskbar dragged very wide (width cap).
- Windows 11 with a vertical taskbar from ExplorerPatcher, StartAllBack or Windhawk.
- Windows 11 with ExplorerPatcher or StartAllBack at the **bottom**, in Deskband mode (attach
  timeout fallback).
- Move the taskbar while the app is running (bottom → left → bottom), in both Taskbar and
  Deskband mode. Deskband should come back when the taskbar returns to the bottom.
- Two monitors with the taskbar on the left of the secondary one.
- An auto-hiding left taskbar.
- Explorer restart.
- 1, 4 and 8 metrics, with numeric values on and off; hover the controls with 1 metric
  (no resize jump).
- Change the primary display from 100% to 150% without signing out, in Taskbar mode with a
  bottom and with a left taskbar: the dock thickness matches the taskbar
  (review-fixes step 2).
- Taskbar mode → Deskband, then move the taskbar to the left: the widget lands at
  `TaskbarDockTop`, or centred if none is saved, not in the bottom-left corner
  (review-fixes step 3).
- Force an attach failure (ExplorerPatcher/StartAllBack at the bottom, Deskband selected),
  then click the widget's layout button repeatedly: it cycles Taskbar ↔ Compact; Settings
  shows the latch hint with Deskband disabled (review-fixes step 1).
- Restart Explorer during the 10 s attach window: the widget ends up attached once, or
  floating if the attach fails, never missing (review-fixes step 5).
- Force an attach to time out (e.g. by suspending Explorer for >10 s with Deskband selected):
  the widget ends up in exactly one place — floating, not both in the taskbar and floating
  (review-fixes step 6).

## Decisions

1. **Scope**: left, right and top all go through the same detection and docking code. Top
   reuses the horizontal layout with flipped corners and margin; no dedicated top layout.
2. **Override**: no "Dock edge" setting. Auto-detection is enough until someone needs an
   override.

## Order

1 → 2 → 5 → 3 → 4 → 6 → 7. Steps 1 and 5 are pure code and can be tested without the UI.
Step 2 comes early because steps 3, 4 and 7 all depend on the edge service.
