# Vertical Taskbar layout: review fixes — plan

**Date:** 2026-11-20
**Status:** Implemented 2026-11-20 — commits `3857cd0`, `5c75fea`, `0a3ca0d`, `e0baaf2`,
`5055ee5`, `08ddffc`, `906a741`. The manual checks below are not done; their still-valid rows
are consolidated in [0014](0014-vertical-bars.md).
**Follows:** [0010-vertical-taskbar-layout.md](0010-vertical-taskbar-layout.md)
(implemented in `90d1321`..`db56325`)
**Out of scope:** the cosmetic items that plan leaves open (the 80px vertical window for
1–2 metrics, stale `ActualWidth` on a first horizontal flip, the duplicate
`RefreshEdgeAndRedock` per work-area change); the manual matrix itself

## Implementation status (2026-11-20)

- **Delivered:** `IDeskbandAvailability`/`DeskbandAvailability` as the single "can Deskband run
  now" source with the session latch, consumed by `WidgetHostManager`, `WidgetViewModel.ToggleLayout`
  and `SettingsViewModel` (latched hint, disabled radio, edge hint no longer double-shows);
  `TaskbarEdgeService` converts the shell thickness with the taskbar monitor's
  `MDT_EFFECTIVE_DPI` and rechecks on `WM_DPICHANGED`; `WidgetWindow` restores the dock offset on
  Deskband → Taskbar only; `CallWindowProcW`/`DefWindowProcW`; `WidgetHostManager` queues a
  recreation that arrives during a switch and replays it from `EndSwitch`; a timed-out attach
  keeps its library task and logs a late fault (Deskband11Lib 1.4.2 has no cancellation overload).
- **Verified:** `dotnet build AiMeter.slnx -c Release` succeeded (0 errors; 0 warnings in the app,
  3 pre-existing nullable warnings in test files); `dotnet test tests/AiMeter.Tests -c Release`
  passed (285 tests, 0 failed). Review round 1 found one non-hermetic new test, fixed in
  `906a741`; round 2 on that fix was clean. `dotnet format --verify-no-changes` flags only
  pre-existing whitespace in `ProviderManager.cs`, `UpdateDownloaderTests.cs` and
  `AssemblyInfo.cs`, none touched here.
- **Not done:** the manual checks below — a live 100% → 150% change, the Deskband → left-taskbar
  fallback, repeated toggling after a forced attach failure, and an Explorer restart during the
  attach window. The Win32, window and host-flow code has no test seam, so those steps are
  compile- and review-verified only.

## Overview

A post-implementation review of the vertical taskbar range found six problems. Three need
fixing before the manual test pass, because the DPI and live-move rows of that matrix would
hit them:

1. **The layout toggle locks up after a failed Deskband attach.** Once the session latch
   `_deskbandUnavailable` is set, the effective mode is Taskbar while the config stays on
   Deskband. `ToggleLayout` computes `NextLayoutMode(Taskbar, available: true)` → Deskband,
   writes the value the config already has, raises no change, and does the same on every
   later click. Settings also still offers Deskband as available.
2. **The primary taskbar's thickness uses a stale DPI.** `TaskbarEdgeService` divides by
   `GetDpiForSystem()`, which for a PerMonitorV2 process keeps the scale from sign-in.
   `WidgetWindow` converts everything else with the window's current monitor scale. After
   the primary display's scaling changes without a sign-out, the dock is too thick or too
   thin (72px at 150% reads as 72 DIPs instead of 48).
3. **A Deskband → Taskbar fallback caused by a taskbar move puts the widget in a corner.**
   The work-area handler sees the axis flip while the effective mode is still Deskband, so
   `RestoreDockOffset` returns early. When the host manager then switches to Taskbar,
   `ViewModel_PropertyChanged` only calls `ApplyModeBehavior`, and `KeepOnScreen` clamps the
   old bottom-dock `Top` into the left edge, ignoring `TaskbarDockTop`.

Three are small hardening items:

4. **The window-procedure calls bind to the ANSI functions.** `CallWindowProc` and
   `DefWindowProc` in `TaskbarEdgeService` have no `CharSet`, so they resolve to the `…A`
   exports while the window is Unicode.
5. **An Explorer restart during a switch is lost.** `OnRecreationRequired` returns on
   `_switching` without queuing anything, so a recreation during the 10 s attach is dropped.
   When it does run while the effective mode is no longer Deskband, it disposes the deskband
   without showing the floating window.
6. **A timed-out attach keeps running unobserved.** `WaitAsync` stops waiting, but the
   library's `AttachWhenLayoutReadyAsync` continues after `DisposeHost()`, and a later
   fault in it goes unobserved.

## Steps

### 1. One source for "can Deskband run now" (fixes 1)

`SettingsViewModel` cannot depend on `WidgetViewModel` (`WidgetViewModel` → `SettingsWindow`
→ `SettingsViewModel` would be a cycle), so the latch moves out of `WidgetHostManager` into a
small shared singleton.

- New `Managers/IDeskbandAvailability.cs` + `DeskbandAvailability.cs`, registered in
  `App.xaml.cs` after `ITaskbarEdgeService`:
  - `bool IsAvailable` — `WidgetViewModel.IsDeskbandAvailable(config.IsDeskbandSupported,
    edge.PrimaryEdge, IsLatched)`.
  - `bool IsLatched` — the session latch; `void MarkUnavailable()` sets it (idempotent).
  - `event EventHandler? Changed` — relays `ITaskbarEdgeService.Changed` and fires once when
    the latch is set.
- Extend the pure helper to `IsDeskbandAvailable(bool osSupported, TaskbarEdge primaryEdge,
  bool latched)`; it stays static so the existing tests keep their shape.
- `WidgetHostManager`: drop the `_deskbandUnavailable` field; `EffectiveMode()` reads
  `IsAvailable`; the attach-failure `catch` calls `MarkUnavailable()`. Subscribe to
  `availability.Changed` instead of `edgeService.Changed` (same `ApplyMode` handler).
- `WidgetViewModel.ToggleLayout`: pass `availability.IsAvailable`. With the latch set, the
  cycle becomes Taskbar → Compact → Taskbar, which matches what is rendered.
- `SettingsViewModel`: `IsDeskbandAvailable` reads the service; raise both properties on
  `availability.Changed`. Add `IsDeskbandLatched` and a hint below the radio buttons:
  "Deskband couldn't attach to the taskbar. AiMeter will try again on the next start." The
  edge hint keeps its condition but excludes the latched case, so only one hint shows.
- The config stays on Deskband when latched (unchanged decision): the next start retries.
  The Settings radio button stays checked but disabled, like the off-bottom-edge case.

### 2. Convert the shell thickness with the primary monitor's current DPI (fixes 2)

In `TaskbarEdgeService.TryQueryPrimary`, replace `GetDpiForSystem()` with the effective DPI
of the monitor holding the taskbar rectangle:
`MonitorFromRect(ref data.rc, MONITOR_DEFAULTTOPRIMARY)` → `GetDpiForMonitor(hmon,
MDT_EFFECTIVE_DPI, out dpiX, out _)` (shcore.dll), falling back to 96 on failure. For a
PerMonitorV2 process this is the scale WPF uses for a window on that monitor, so the
thickness matches `GetMonitorAndWorkBoundsForWindow`.

The cached `_primaryThickness` then changes when the scale changes. Check that a scaling
change actually reaches `Recheck`: Explorer broadcasts `SPI_SETWORKAREA` when it resizes the
taskbar. If it doesn't, also handle `WM_DPICHANGED` (0x02E0) in `WndProc`; the hidden window
sits at 0,0, on the primary monitor.

### 3. Restore the dock offset when Deskband falls back to Taskbar (fixes 3)

In `WidgetWindow`, keep a `_lastEffectiveMode` field (initialized from the view model in the
constructor). In `ViewModel_PropertyChanged`, on `EffectiveLayoutMode`:

```csharp
var previous = _lastEffectiveMode;
_lastEffectiveMode = _viewModel.EffectiveLayoutMode;
ApplyModeBehavior();
if (previous == WidgetLayoutMode.Deskband && _lastEffectiveMode == WidgetLayoutMode.Taskbar)
{
    RestoreDockOffset();
}
```

`RestoreDockOffset` already returns early before the first positioning, so a window that has
never been shown keeps using `ApplyInitialPosition`. Compact → Taskbar keeps today's
behavior (it keeps the current position); see Decisions.

### 4. Bind the Unicode window-procedure functions (fixes 4)

Add `CharSet = CharSet.Unicode` to the `CallWindowProc` and `DefWindowProc` imports in
`TaskbarEdgeService` (or `EntryPoint = "CallWindowProcW"` / `"DefWindowProcW"`, matching the
`SetWindowLongPtrW` style already in the file).

### 5. Queue a recreation that arrives during a switch (fixes 5)

In `WidgetHostManager`:

- Add `private bool _recreatePending;`.
- `OnRecreationRequired` becomes synchronous:
  ```csharp
  if (_disposed) return;
  if (_switching) { _recreatePending = true; return; }
  DisposeDeskband();
  ApplyMode();
  ```
  `ApplyMode` already creates and attaches when the effective mode is Deskband and
  `_deskband` is null, and otherwise shows the floating window, which also covers the
  case where the mode moved off Deskband.
- `EndSwitch`: after clearing `_switching`, check `_recreatePending` first (clear it and
  `_applyAgain`, then `DisposeDeskband(); ApplyMode();`), else the existing `_applyAgain`
  path. The recreation pass re-evaluates the mode, so it covers a queued apply too.

### 6. Observe a timed-out attach (fixes 6)

- Check `Deskband11Lib.Wpf` 1.4.2 for an `AttachWhenLayoutReadyAsync(CancellationToken)`
  overload. Reflection on the package DLL couldn't load the types, so check the package's
  source or a decompiler. If the overload exists, thread a token through
  `DeskbandWidgetWindow.PrepareAsync(CancellationToken)` and pass `cts.Token`.
- Either way, keep the `PrepareAsync` task in `TryCreateAndAttachDeskbandAsync`. In the
  `catch`, if it isn't completed, attach
  `ContinueWith(t => _logger?.LogWarning(t.Exception, …), TaskContinuationOptions.OnlyOnFaulted)`
  so a late fault is logged rather than unobserved.
- Add a manual check: after a forced timeout, the widget doesn't end up both in the taskbar
  and floating.

## Tests

- `WidgetLayoutModeTests`: `IsDeskbandAvailable` returns false when latched, even with a
  bottom edge and OS support; `NextLayoutMode(Taskbar, IsDeskbandAvailable(…, latched: true))`
  returns Compact (the lock-up from finding 1).
- New `DeskbandAvailabilityTests` with `FakeTaskbarEdgeService` and the existing settings
  fakes: `IsAvailable` follows the edge; `MarkUnavailable` sets `IsLatched`, makes
  `IsAvailable` false and raises `Changed` once; a second call raises nothing; an edge change
  is relayed.
- `SettingsViewModel*Tests`: update the constructors for the new dependency; add one test
  where `MarkUnavailable` raises `PropertyChanged` for `IsDeskbandAvailable` and
  `IsDeskbandLatched`.
- Steps 2–5 touch Win32, window code and the async host flow, which have no test seams
  today; they are covered by the manual checks below.

## Manual checks

Add these rows to the parent plan's manual matrix:

- Change the primary display from 100% to 150% without signing out, in Taskbar mode with a
  bottom and with a left taskbar: the dock thickness matches the taskbar (step 2).
- Taskbar mode → Deskband, then move the taskbar to the left: the widget lands at
  `TaskbarDockTop`, or centred if none is saved, not in the bottom-left corner (step 3).
- Force an attach failure (ExplorerPatcher/StartAllBack at the bottom, Deskband selected),
  then click the widget's layout button repeatedly: it cycles Taskbar ↔ Compact; Settings
  shows the latch hint with Deskband disabled (step 1).
- Restart Explorer during the 10 s attach window: the widget ends up attached once, or
  floating if the attach fails, never missing (step 5).

## Decisions

- **Latch in a shared service, not on `WidgetViewModel`:** avoids the DI cycle through
  `SettingsWindow`, and gives the host manager, the widget toggle and Settings one answer.
- **Restore only on Deskband → Taskbar:** restoring on every entry into Taskbar would also
  change Compact → Taskbar. That is harmless on a horizontal dock (`WidgetLeft` is shared)
  but would jump the widget on a vertical one. Keep the narrow fix; revisit if the manual
  pass shows Compact → Taskbar on a vertical taskbar looks wrong.
- **DPI from the taskbar's monitor rather than work-area insets:** keeps the shell as the
  single source for the primary taskbar, so auto-hide (zero inset) and other appbars on the
  same edge behave as today.
- **The latch hint is new UI text:** it is the only place the user learns why Deskband is
  disabled for the session. Drop it if you prefer the radio button just to be disabled.

## Order

One commit per step, in order 1 → 6, each with its tests. Run
`dotnet build AiMeter.slnx -c Release` and `dotnet test tests/AiMeter.Tests -c Release` once
after step 6, then the manual checks above.
