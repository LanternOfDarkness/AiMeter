# Tray flyout: usage popup, tray-only mode, and in-popup updates — plan

**Date:** 2026-11-20 (revised 2026-11-30)
**Status:** Implemented 2026-11-30 — commits `87f4504`, `5d948f0`, `7cb6489`, `6907f20`.
The manual popup checks below are not done, and `docs/tray-popup.png` is not captured; both
remain for the user.
**Revision 2026-11-30:** extends the original tray-flyout plan with tray-only mode, the gear
header, and the update banner. The original placement and DWM analysis is carried over.
**Out of scope:** light theme; acrylic/Mica; editing metrics, labels or colors inside the
popup; per-account warning lines; a tray-icon update badge; notification history; reordering
metrics in the popup; a separate popup for Deskband.

## Overview

Today a left click on the tray icon calls `ShowWidgetCommand`, which re-shows the floating
widget; Settings is only reachable from the widget, the tray context menu, or a double click.
This plan makes the tray icon the primary surface:

1. **Single left click opens a small usage popup** anchored to the tray icon, in the style of
   the Windows 11 quick-settings flyout. It lists every selected metric with its value and
   reset time, has a **refresh** button, a **gear** that opens Settings, and an **update
   banner** when a newer release is available.
2. **Tray-only mode**: a persisted `AppConfig.WidgetVisible = false` hides the floating widget
   *and* the Deskband, so the popup is the only place limits are visible. The popup's footer
   toggles between **Hide widget** and **Show widget** without opening Settings. Showing the
   widget restores whichever layout (Compact / Taskbar / Deskband) was selected.
3. The existing right-click context menu stays as the secondary surface. The popup replaces
   the double-click-to-Settings affordance.

```text
┌────────────────────────────────────────────┐
│ AiMeter                         ⟳     ⚙     │  header + refresh + gear
│ Updated 2 min ago                          │  or "Offline · data from 14:05"
├────────────────────────────────────────────┤
│ Claude 5h                            68%   │
│ ██████████████░░░░░░░░░                    │
│ resets in 2h 10m                           │
│                                            │
│ Claude week                          21% ⚠ │
│ ████░░░░░░░░░░░░░░░░░░░                    │
│ stale · last update 42 min ago             │
│                                            │
│ OpenCode Rolling                    92%    │
│ ████████████████████░░                     │
│ resets in 4h 05m                           │
├────────────────────────────────────────────┤
│ ⬆ Update to v2.3.0 available            →  │  only when HasAvailableUpdate
├────────────────────────────────────────────┤
│ Hide widget                                │  or "Show widget" in tray-only mode
└────────────────────────────────────────────┘
```

Behaviour states:

- **Loading** (`!HasFetchedOnce`): three grey skeleton rows.
- **No service connected** (`IsEmptyState`): one line "No services connected" and a primary
  **Open settings** button.
- **Signed in, no metrics selected**: "No metrics selected" plus **Open settings** (Metrics
  tab is where they are chosen; opening the window is enough for v1).
- **Stale data**: an amber subtitle and a ⚠ in the affected rows. Fully stale reads
  "Offline · data from HH:mm"; mixed reads "Updated N min ago · some values stale".
- **Update available**: banner between the list and the footer; clicking it hides the popup
  and opens the update window. The existing tray balloon is unchanged.

## Where things stand (verified 2026-11-30)

- `App.xaml` binds `LeftClickCommand="{Binding ShowWidgetCommand}"`,
  `DoubleClickCommand="{Binding ShowSettingsCommand}"`, and `NoLeftClickDelay="True"`.
  With no click delay, a double click already executes the left-click command first.
- `TrayViewModel` owns `ShowWidget`, `ShowSettings`, `ShowUpdate`, `CheckForUpdates`, `Exit`,
  plus `HasAvailableUpdate` / `AvailableUpdateText` relayed from `IUpdateManager.StateChanged`
  through `IUiDispatcher`.
- `WidgetHostManager` owns the floating/Deskband switch. It reacts only to
  `AppConfig.WidgetLayoutMode` (and taskbar availability), hides the floating window through
  `WidgetWindow.HideByUser()` in Deskband mode, and re-shows it for every other mode.
  `WidgetWindow` has a 3 s self-heal timer that respects `IsUserHidden`.
- `AppConfig.WidgetLayoutMode` is `Compact | Taskbar | Deskband`; Settings renders it as three
  radios in the Widget ▸ LAYOUT card. There is no persisted "no widget" state: the widget's
  X button only sets the transient `WidgetWindow.IsUserHidden`.
- `IProviderManager.Metrics` contains only the user-selected, non-placeholder metrics.
  `HasFetchedOnce`, `Metrics.CollectionChanged` and the session flags on `AppConfig` drive the
  widget's skeleton/empty/real states. `UsageMetric` exposes `DisplayName`,
  `RemainingPercentage`, `ResetTime`, `WindowDuration`, `IsStale`, `LastUpdatedUtc`,
  `IsMoneyMetric`, `IsUnbounded`, `ValueText`, `TooltipDetail`, `CustomColor`.
- Converters and templates already exist in `Styles/WidgetStyles.xaml`
  (`MetricBarColorConverter`, `ResetTimeConverter`, `StaleAgeConverter`,
  `PercentageToWidthConverter`, `CompactMetricRow`).
- `ScreenMath` has pure `ClampToBounds`, `DetectTaskbarEdge`, `ClampDockThickness`, and
  `DockPosition`; tests follow a simple numeric style in `ScreenMathTests`.
- `SettingsWindow`, `UpdateWindow`, `WidgetWindow`, `WidgetViewModel`, and
  `UpdateViewModel` are DI singletons. Settings/Update hide instead of closing.
- `UpdateViewModel` already exposes `HasAvailableUpdate`, `NewVersionText`,
  `EnsureFirstCheck()` and the consent commands; `UpdateWindow.ShowOrActivate()` calls
  `EnsureFirstCheck()`.

## Decisions

| # | Decision |
|---|----------|
| D1 | **Left click toggles the popup.** `DoubleClickCommand` is removed: with `NoLeftClickDelay` it would open the popup and Settings together, and the gear replaces it. |
| D2 | **Right click keeps the context menu.** `Show Widget` remains; a `Hide Widget` item is added. Both delegate to `WidgetHostManager`, so the menu and the popup cannot disagree. |
| D3 | **Tray-only mode is `AppConfig.WidgetVisible`, not a fourth layout enum.** It composes with Compact/Taskbar/Deskband, needs no enum migration, and restoring is just `WidgetVisible = true`. It hides the Deskband too — "tray only" must mean no on-screen widget. |
| D4 | **The popup is a real `Window`, not `TrayPopup`.** One singleton, hidden rather than closed. A real window gets DWM rounded corners, correct focus/DPI, and Esc/`Deactivated` handling. |
| D5 | **Solid dark background, no acrylic in v1.** `WindowStyle=None`, `Background=#1C1C1E`, DWM `DWMWCP_ROUND`; if the DWM call fails, square corners are the only degradation. Acrylic would require a layered window, which disables ClearType and adds failure modes for little gain. |
| D6 | **The popup always shows numbers**, independent of `AppConfig.ShowNumericValues`; it is the detail view. The widget keeps its own setting. |
| D7 | **The gear opens Settings; the footer toggles the widget.** No other navigation in the popup. Update is the banner only. |
| D8 | **Popup hide/show persists immediately.** There is no Save button in the popup, so `WidgetVisible` is written and saved at once. The Settings checkbox follows the existing explicit-Save convention. |
| D9 | **One popup for every layout and taskbar edge.** It anchors to the tray icon; Deskband hides it the same way. |
| D10 | **Reuse metric presentation, not `CompactMetricRow`.** The widget row is pinned to the widget's font/bar-width settings. The popup gets a `FlyoutMetricRow` template sharing the converters and `UsageMetric`. |

## Steps

### 1. Tray-only mode — config, policy, host manager, Settings

Files: `Models/AppConfig.cs`, `Managers/WidgetPresentation.cs` (new),
`Managers/WidgetHostManager.cs`, `Views/SettingsWindow.xaml`.

- `AppConfig`: add `[ObservableProperty] private bool _widgetVisible = true;` near
  `WidgetLayoutMode`. Absent in old `settings.json` → deserializes as `true`, so existing users
  see no change.
- New pure `WidgetPresentation` policy, used by the host manager so the hidden-mode matrix is
  unit-testable:

  ```csharp
  public static bool ShouldShowFloating(WidgetLayoutMode effective, bool widgetVisible)
      => widgetVisible && effective != WidgetLayoutMode.Deskband;

  public static bool ShouldAttachDeskband(WidgetLayoutMode effective, bool widgetVisible)
      => widgetVisible && effective == WidgetLayoutMode.Deskband;
  ```

- `WidgetHostManager`:
  - `OnConfigChanged` also reacts to `WidgetVisible`.
  - In `ApplyMode`, after resolving `effective` and setting `EffectiveLayoutMode`: if
    `!config.WidgetVisible`, call `DisposeDeskband()`, `_floating.HideByUser()` and return —
    before any Deskband attach or floating `Show()`.
  - Route the existing show/attach branches through `WidgetPresentation`.
  - Re-check `WidgetVisible` after `TryCreateAndAttachDeskbandAsync` and after the Deskband
    failure fallback, so a hide requested during the up-to-10 s attach cannot leave a window
    visible.
  - `ShowWidget()`: if `WidgetVisible` is false, set it true and `Save()` first (the config
    change makes `ApplyMode` show or attach); then keep the existing non-Deskband
    show/activate. A Deskband attach is asynchronous, so no further action here.
  - New `HideWidget()`: set `WidgetVisible = false` and `Save()`; no-op when already false.
- `SettingsWindow.xaml`, Widget ▸ LAYOUT card, under the radios:

  ```xml
  <CheckBox Content="Show the widget" IsChecked="{Binding Config.WidgetVisible}"
            Margin="0,12,0,4" />
  <TextBlock Text="Turn off for tray-only mode: left-click the tray icon to see usage. The layout above applies when the widget is shown."
             Style="{StaticResource HintText}" />
  ```

  No `SettingsViewModel` change is needed: the binding edits `Config`, and the host manager
  reacts live. The existing Save button persists it.
- Leave `WidgetViewModel.ToggleLayout` alone; while hidden the widget is not clickable, and
  changing the saved layout in Settings is valid for the next show.

### 2. Placement math and popup toggle guard (pure, testable)

Files: `Windowing/ScreenMath.cs`, `Windowing/FlyoutToggle.cs` (new).

Add to `ScreenMath` (same double-based, WPF-free style as `DockPosition`):

```csharp
public static (double Left, double Top) FlyoutPosition(
    TaskbarEdge edge,
    double workLeft, double workTop, double workWidth, double workHeight,
    double anchorX, double anchorY,
    double flyoutWidth, double flyoutHeight,
    double margin = 12);
```

- Bottom: right edge centred on `anchorX`, clamped into the work area; `Top = workBottom -
  height - margin`.
- Top: same horizontal clamp; `Top = workTop + margin`.
- Left / Right: vertically centred on `anchorY`, clamped; horizontal `margin` inside the work
  area on the taskbar side.
- If the popup is taller/wider than the work area minus margins, pin the top-left to the work
  area origin (same "keep the top-left visible" rule as `ClampToBounds`).
- Anchor near the right end of a bottom taskbar must clamp, not run off-screen; the tray icon
  is almost always there.

New `FlyoutToggle`:

```csharp
public static bool ShouldOpen(DateTime? lastHiddenUtc, DateTime nowUtc, TimeSpan? guard = null);
```

Default guard: 300 ms. Rationale: clicking the icon while the popup is open deactivates the
popup first, which hides it; without the guard the same click would reopen it.

### 3. Monitor/DPI and DWM interop

Files: `Interop/WindowEffects.cs` (new), `Interop/MonitorInfo.cs` (new).

- `WindowEffects.ApplyRoundedCorners(nint hwnd)`:
  `DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE=33, DWMWCP_ROUND=2)`.
  Return the HRESULT or bool; callers ignore failure (square corners are acceptable).
  Keep `DarkTitleBar` as-is; one extra `DwmSetWindowAttribute` declaration is cheaper than a
  refactor.
- `MonitorInfo.FromPoint(Point physicalPoint)`:
  `MonitorFromPoint` + `GetMonitorInfo` + `GetDpiForMonitor(MDT_EFFECTIVE_DPI)`; return the
  monitor rect, work-area rect and scale. Used by the popup to convert the cursor anchor and
  bounds from device pixels to DIPs before calling `ScreenMath`. The app is already
  PerMonitorV2 (`app.manifest`), so this is the only conversion needed.
- The window calls both on `SourceInitialized` / first show; no work at startup, so no ghost
  HWND is created before the user asks for the popup.

### 4. Shared presentation state and flyout view model

Files: `ViewModels/MetricPresentation.cs` (new), `ViewModels/WidgetViewModel.cs`,
`ViewModels/TrayFlyoutViewModel.cs` (new), `Models/TrayFlyoutAction.cs` (new),
`tests/AiMeter.Tests/Fakes/FakeProviderManager.cs` (new).

- Extract the empty/skeleton rules so the widget and popup cannot drift:

  ```csharp
  public static bool IsEmptyState(bool hasFetchedOnce, AppConfig config);
  public static bool ShowSkeleton(bool hasFetchedOnce, int metricCount, bool isEmpty);
  public static bool ShowRealContent(bool hasFetchedOnce, int metricCount, bool isEmpty);
  ```

  `WidgetViewModel` delegates its existing computed properties to these; the Deskband uses
  the same `WidgetViewModel`, so it follows automatically.

- `TrayFlyoutViewModel` dependencies: `IProviderManager`, `ISettingsManager`,
  `UpdateViewModel`, `TimeProvider`. No window types, so it is testable with fakes.
- Exposes:
  - `Metrics` (the live `IProviderManager.Metrics` collection), `HasFetchedOnce`,
    `IsEmptyState`, `ShowSkeleton`, `ShowRealContent`, `HasNoVisibleMetrics`.
  - `IsWidgetVisible` read from `Config.WidgetVisible`, relayed on config change;
    `WidgetActionText` = "Hide widget" / "Show widget".
  - `Now` (local time) and `UpdatedText`. `Tick()` refreshes `Now`; the window runs a 30 s
    timer only while visible. Formatting helper:
    `FormatUpdatedText(DateTime? newestUtc, bool allStale, bool anyStale, DateTimeOffset now)`
    → "Waiting for first update…", "Offline · data from HH:mm", "Updated just now",
    "Updated N min ago", or "Updated N min ago · some values stale". A distinct
    `IsUpdatedStale` drives the amber subtitle.
  - `RefreshCommand` (`AsyncRelayCommand` → `IProviderManager.RefreshAsync()`); XAML disables
    the button while `IsRunning`.
  - `ToggleWidgetCommand`, `OpenSettingsCommand`, `OpenUpdateCommand`. Each raises
    `NavigationRequested(TrayFlyoutAction)`; the window performs the actual hide + navigation.
    This keeps `SettingsWindow`/`UpdateWindow`/`WidgetHostManager` out of the view model.
  - `Updates` (the shared `UpdateViewModel`) for `HasAvailableUpdate` / `NewVersionText`.
- Subscribe to `IProviderManager.PropertyChanged` (`HasFetchedOnce`) and
  `Config.PropertyChanged` (session flags, `WidgetVisible`); subscribe to metric
  `PropertyChanged` for `LastUpdatedUtc`/`IsStale` so the subtitle updates on a poll without
  waiting for the 30 s tick.

### 5. Popup window

Files: `Views/TrayFlyoutWindow.xaml`, `Views/TrayFlyoutWindow.xaml.cs` (new).

Window properties: `WindowStyle="None"`, `ResizeMode="NoResize"`, `ShowInTaskbar="False"`,
`Topmost="True"`, `SizeToContent="Height"`, `Width="360"`, `MaxHeight="560"`,
`WindowStartupLocation="Manual"`, `Background="#1C1C1E"`, `UseLayoutRounding="True"`,
`SnapsToDevicePixels="True"`, font Segoe UI Variable / Segoe UI fallback.

- `SourceInitialized`: add `WS_EX_TOOLWINDOW` (never Alt+Tab); do **not** add
  `WS_EX_NOACTIVATE` (the popup needs focus for Esc and `Deactivated`); apply rounded corners.
- `ShowAt(Point anchorPixels)`:
  1. If not shown, set `Opacity=0`, park at `-10000,-10000`, `Show()`, `UpdateLayout()`.
  2. `MonitorInfo.FromPoint(anchorPixels)`; convert anchor/work to DIPs; determine the edge
     with `ITaskbarEdgeService.DetectForMonitor(monitor, work)`.
  3. `ScreenMath.FlyoutPosition(...)` with `ActualWidth`/`ActualHeight`.
  4. Set `Left`/`Top`, `Opacity=1`, `Activate()`; if `!IsActive`, call
     `SetForegroundWindow(hwnd)` once.
  5. Focus the header's Settings button so Tab/Esc work immediately.
  6. Store the anchor/edge and re-run placement on `SizeChanged` while visible, so a list that
     grows after a poll stays bottom-aligned instead of growing off-screen.
- Close triggers: `Deactivated`, Esc (`PreviewKeyDown`), footer/navigation actions, a second
  tray click. All route to `HideFlyout()`, which records `LastHiddenUtc` and calls `Hide()`.
  Cancel `Closing` and hide instead; the window is a singleton.
- `HideFlyout()` must not run when the app is shutting down; guard with
  `Application.Current.ShutdownMode`/a disposed flag is unnecessary because `Shutdown` closes
  windows directly, but do not navigate from a close.
- XAML:
  - Header: "AiMeter" + subtitle; refresh and gear icon buttons (`Segoe Fluent Icons`
    `&#xE72C;` and `&#xE713;`, tooltips, transparent dark button style).
  - Body: `ScrollViewer MaxHeight="360"` around an `ItemsControl` with a local
    `FlyoutMetricRow` template:
    - label line (`DisplayName`, right-aligned value), bar, footer (`ResetTimeConverter` and
      stale text).
    - value: `RemainingPercentage` normally, `ValueText` when `IsMoneyMetric` (same
      `DataTrigger` pattern as `CompactMetricRow`).
    - bar: a `ProgressBar` with a minimal dark `ControlTemplate` (`PART_Track` +
      `PART_Indicator`), `Value="{Binding RemainingPercentage}"`, `Foreground` from
      `MetricBarColorConverter`; collapsed when `IsUnbounded`, 0.45 opacity when stale.
    - stale ⚠ and tooltip using `StaleAgeConverter`.
    - always show numbers; do not bind `ShowNumericValues`.
  - States: skeleton rows, empty state with an **Open settings** button, no-metrics state.
  - Update banner: a full-width transparent button, visible on
    `Updates.HasAvailableUpdate`, text "Update to {Updates.NewVersionText} available", command
    `OpenUpdateCommand`. Hidden otherwise.
  - Footer: `Button Content="{Binding WidgetActionText}" Command="{Binding ToggleWidgetCommand}"`.
  - 1 px `#33FFFFFF` border; the DWM corner preference clips it.

### 6. Tray wiring and DI

Files: `App.xaml`, `App.xaml.cs`, `ViewModels/TrayViewModel.cs`.

- `App.xaml`: `LeftClickCommand="{Binding ToggleFlyoutCommand}"`; remove
  `DoubleClickCommand`. Keep `NoLeftClickDelay="True"`.
- Tray context menu: keep the update item, `Show Widget`, Settings, Check for updates, Exit;
  add `Hide Widget` next to `Show Widget` (`HideWidgetCommand` → host manager).
- `TrayViewModel`:
  - Inject `TrayFlyoutWindow`; add `ToggleFlyoutCommand`.
  - `ToggleFlyout`: if `IsVisible` → `HideFlyout()`. Otherwise, if
    `FlyoutToggle.ShouldOpen(flyout.LastHiddenUtc, DateTime.UtcNow)` and `GetCursorPos`
    succeeds → `ShowAt(cursor)`; on `GetCursorPos` failure use the primary work-area
    bottom-right corner as the anchor.
  - `HideWidgetCommand` → `WidgetHostManager.HideWidget()`.
  - Keep `ShowWidgetCommand` bound to `WidgetHostManager.ShowWidget()`; it now clears
    tray-only mode.
- `App.xaml.cs`: register `TrayFlyoutViewModel` and `TrayFlyoutWindow` as singletons. The
  window constructor takes the VM, `SettingsWindow`, `UpdateWindow`, `WidgetHostManager`, and
  `ITaskbarEdgeService`; it handles `NavigationRequested` by hiding first, then dispatching to
  the right target. No DI cycle: the VM depends only on managers, the window depends on
  windows/managers, and `TrayViewModel` depends on the window.

### 7. Docs

Files: `README.md`, `CHANGELOG.md`, `docs/design.md`.

- README: replace the tray bullet with the popup, gear, update banner and tray-only mode;
  mention that "Show widget" restores the selected layout.
- CHANGELOG: add an `## [Unreleased]` section with the popup, tray-only mode, and the
  double-click removal.
- `docs/design.md`: update the tray section (single click = popup, right click = menu,
  double click removed) and add tray-only mode to the layout description.
- Add `docs/tray-popup.png` after the implementation is visually verified; link it from the
  README only then.

## Tests

No new packages. Add:

- `ScreenMathTests`: `FlyoutPosition` for bottom/top/left/right; anchor at the left and right
  ends (clamping); a popup taller than the work area (top-left pinned); a secondary monitor
  with a non-zero origin.
- `FlyoutToggleTests`: reopen suppressed within 300 ms of a hide, allowed after; no previous
  hide opens immediately.
- `WidgetPresentationTests`: visible + Compact/Taskbar → floating only; visible + Deskband →
  deskband only; hidden + any mode → nothing.
- `MetricPresentationTests`: empty state for no sessions; false before the first poll; false
  with any session; skeleton/real matrix.
- `TrayFlyoutViewModelTests` (with `FakeProviderManager`, `FakeSettingsManager`,
  `FakeTimeProvider`, `FakeUpdateManager`/real `UpdateViewModel`):
  - `UpdatedText` fresh, minutes, fully stale ("Offline · data from HH:mm"), mixed stale;
  - `IsEmptyState` / `HasNoVisibleMetrics`;
  - `WidgetActionText` and `ToggleWidgetCommand` action for visible/hidden;
  - `OpenSettingsCommand` / `OpenUpdateCommand` raise the expected action;
  - update banner state follows `HasAvailableUpdate`.
- Existing tests: check `WidgetLayoutModeTests`/`WidgetViewModel` static tests still pass after
  the presentation extraction; no test should pin the old two-branch
  `WidgetHostManager.ApplyMode` shape.

## Manual checks

- Left click opens the popup with the taskbar at bottom, top, left and right; the popup stays
  inside the work area and next to the tray.
- Icon in the overflow (`^`) panel: the popup opens next to the overflow panel, not at the
  screen corner.
- Second left click closes it; clicking elsewhere closes it; Esc closes it; right-clicking the
  icon closes it and opens the context menu.
- Transparency effects on/off: solid dark popup with rounded corners in both cases; text is
  crisp (ClearType), no black/transparent halo.
- 100 % and 150 % DPI monitors side by side: correct position, size and text on each;
  secondary-monitor tray icon uses that monitor's work area.
- Popup shows: loading skeleton, no-service state, no-metrics state, fresh values, fully
  stale/offline values, mixed stale values, money metrics, unbounded money metrics.
- Gear opens Settings once (singleton), popup is gone.
- Update banner appears only when `HasAvailableUpdate`; clicking it opens the update window;
  the tray balloon still appears; "Skip this version" hides the banner but keeps the version
  installable from Settings → Updates.
- Tray-only mode: uncheck **Show the widget** in Settings, Save → floating widget and
  Deskband disappear; restart → still no widget; popup still shows usage; popup
  **Show widget** restores the previously selected layout; tray **Show Widget** does the same.
- Popup **Hide widget** persists tray-only mode; popup **Show widget** reverses it.
- Deskband selected + tray-only → no deskband host; showing re-attaches (or falls back to
  Taskbar as today on failure).
- The popup never appears in Alt+Tab and never steals focus from the app behind it while
  closed.
- Double click on the tray icon does not leave Settings open on top of the popup.
- Existing widget behaviors still work: X-button hide/self-heal, hover controls, drag/clamp,
  layout toggle, update balloon.

## Risks and mitigations

- **Deactivation ordering** is the main interaction risk: clicking the tray icon while the
  popup is open can hide it before `ToggleFlyout` runs. The 300 ms `FlyoutToggle` guard is the
  fix; test both orderings in the window.
- **Mixed-DPI placement** is the second risk. Compute everything in device pixels from the
  cursor/monitor, convert once with the target monitor's scale, then call the pure DIP
  placement; never use `SystemParameters.WorkArea` (primary-monitor only).
- **Deskband attach latency** (up to 10 s): "Show widget" in tray-only + Deskband mode has no
  immediate visual feedback. Accept for v1; the existing fallback still applies. Do not block
  the UI thread.
- **Settings live preview vs Save**: unchecking **Show the widget** hides immediately but only
  persists on Save, matching the existing appearance controls. The popup's own toggle saves
  immediately (D8). Document this in the hint text if it feels surprising.
- **Skeleton height**: use fixed-height skeleton rows so a bottom-anchored popup does not jump
  when the first poll replaces them; the `SizeChanged` re-placement handles the rest.

## Order

1. Tray-only mode (step 1) — independent of the popup and testable alone.
2. Pure placement/toggle math (step 2) and interop (step 3).
3. Presentation extraction + flyout view model (step 4).
4. Popup window (step 5).
5. Tray wiring/DI (step 6).
6. Docs and screenshot (step 7).

Steps 1 and 2 can land separately; step 5 depends on 2–4. Run
`dotnet build AiMeter.slnx -c Release` and `dotnet test tests/AiMeter.Tests -c Release`
once at the join; the popup's manual checks above cannot be replaced by unit tests.

## Coordination with other plans

- **0015 (autostart tray toggle):** both plans add items to the `App.xaml` tray context
  menu and members to `TrayViewModel` — this plan's "Hide Widget" next to "Show Widget",
  0015's checkable item between "Settings" and "Check for updates…". No conflict; land
  0015 first (smaller, low-risk) rather than editing `App.xaml` in parallel branches.
- **0007 (Settings Save/Cancel):** step 1's Settings copy ("the existing Save button
  persists it") was written against today's footer. Under 0007 the **Show the widget**
  checkbox previews live and persists on Save — exactly what the *Settings live preview
  vs Save* risk already specifies — so only that wording needs a re-read if 0007 lands
  first.
