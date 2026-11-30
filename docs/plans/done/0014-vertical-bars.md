# Vertical bars (bar orientation switch) — plan

**Date:** 2026-11-30
**Status:** Implemented 2026-11-30 — commits `c504cc6`, `cd5dd48`. It builds on the implemented
[0010](0010-vertical-taskbar-layout.md) and
[0011](0011-vertical-taskbar-review-fixes.md), whose still-unexecuted manual rows are
folded into Manual checks below, making this plan self-contained. The manual checks below are
not done; they remain for the user.
**User decisions (2026-11-30):** the Deskband bottom-edge gate is relaxed (Deskband may attach to a
left/right taskbar, with the 10 s attach latch as the guard), and the Horizontal/Vertical override
applies uniformly in all modes, Taskbar mode included.

## Overview

Today the bar fill's axis is hardcoded per mode: Compact and Deskband always render horizontal
rows, and Taskbar mode picks vertical-fill columns for a bottom/top taskbar and horizontal rows
for a left/right one. This plan adds one setting, **Bar orientation: Horizontal / Vertical / Auto
(default)**, that controls the fill axis in every mode:

- **Auto** follows the taskbar, preserving today's look wherever it exists today:
  - Compact / Deskband: vertical bars when the taskbar is docked left or right (the new
    behavior this feature is for), horizontal otherwise.
  - Taskbar mode: unchanged geometry-driven choice — vertical columns on a bottom/top
    taskbar, horizontal rows on a left/right one.
- **Horizontal** / **Vertical** force the axis in every mode, Taskbar mode included.

Deskband also stops being disabled on a non-bottom primary taskbar: the availability gate drops
its edge check, so on a vertical taskbar (Windhawk/ExplorerPatcher/StartAllBack) the library may
attach, and the deskband then renders vertical-fill columns that fit the tall narrow strip. The
existing 10 s attach timeout plus session latch remains the real guard against a shell that
cannot host it; that was always the primary defense (see the 2026-11-20 vertical-taskbar plan,
step 7 — the edge check was only a "fast early filter").

## Where things stand

- **Compact** (`Styles/WidgetStyles.xaml`, `CompactMetricRow`): one rich row per metric —
  custom/full label, a 6 px-tall `BarWidth`-wide track, %, reset — inside a vertical `WrapPanel`
  (`MaxHeight = CompactColumnMaxHeight`, `BarsPerColumn` rows per column, wrap right).
- **Deskband** (`Views/DeskbandWidgetWindow.xaml`): the same `CompactMetricRow`, two per column
  (`DeskbandColumnMaxHeight`), wrapping right. Host is `SizeToContent="Width"`; height comes from
  the taskbar strip.
- **Taskbar mode** (`Views/WidgetWindow.xaml`): an `ItemsControl` Style swaps
  `TaskbarMetricColumn` (28 px vertical-fill columns, horizontal `StackPanel`) ↔
  `TaskbarMetricRow` (horizontal-fill rows, vertical `StackPanel`) on a `DataTrigger` on
  `IsVerticalTaskbar`; skeletons and `RootBorderStyle` corners key off the real edge.
- **Resolution inputs already exist**: `WidgetViewModel.TaskbarEdge`/`IsVerticalTaskbar` (set by
  `WidgetWindow`, refreshed even while hidden via `EdgeService_Changed`) and
  `EffectiveLayoutMode` (kept current by `WidgetHostManager`).
- **Deskband gate**: `WidgetViewModel.IsDeskbandAvailable(osSupported, primaryEdge, latched)`
  requires `primaryEdge == Bottom`; `SettingsViewModel.IsDeskbandEdgeBlocked` shows the
  "Requires the taskbar at the bottom" hint in Settings.
- **Converters**: `PercentageWidthMultiConverter` turns (remaining%, length) into a clamped
  length — usable for a fill's `Height` exactly as for its `Width`. `GapToMarginConverter`'s
  existing `Left` parameter covers horizontal cell spacing in a row of columns, so no converter
  changes are needed.

## Steps

### 1. Model + config

- New `Models/BarOrientation.cs`: `enum BarOrientation { Horizontal, Vertical, Auto }`.
- `AppConfig`: `[ObservableProperty] private BarOrientation _barOrientation = BarOrientation.Auto;`
  near `BarColorMode`. New serialized field with a safe default; no migration concerns (an absent
  value deserializes to Auto).

### 2. Resolution (pure, testable) — `ViewModels/WidgetViewModel.cs`

- Static decision method, in the style of `NextLayoutMode` / `ResolvePersistedPosition`:

  ```csharp
  public static bool ResolveBarVertical(BarOrientation setting, WidgetLayoutMode mode, TaskbarEdge edge)
  ```
  - `Horizontal` → false; `Vertical` → true (uniform, every mode).
  - `Auto`:
    - `mode == Taskbar` → `edge is Bottom or Top` (today's column/row choice);
    - otherwise (Compact, Deskband) → `edge is Left or Right`.

- Observable, non-persisted `public bool IsBarVertical => ResolveBarVertical(Config.BarOrientation,
  EffectiveLayoutMode, TaskbarEdge);` with relays:
  - existing `Config.PropertyChanged` handler: also relay on `nameof(AppConfig.BarOrientation)`;
  - `OnTaskbarEdgeChanged`: also raise `IsBarVertical`;
  - new `partial void OnEffectiveLayoutModeChanged(...)` raising `IsBarVertical`
    (`WidgetHostManager` already drives that property on every mode switch).

### 3. Taskbar mode consumes the resolved value — `Views/WidgetWindow.xaml`

- The taskbar `ItemsControl` Style's template/panel swap trigger: `IsVerticalTaskbar` →
  `IsBarVertical`. Auto keeps byte-identical behavior; forced values select the other family.
- Both taskbar skeletons (horizontal strip / vertical stack): key their
  `IsVerticalTaskbar` conditions on `IsBarVertical` so the skeleton always matches the chosen
  template.
- Everything geometric stays keyed on the **real edge**, unchanged: `RootBorderStyle` corner and
  margin triggers, `WidgetIconButton` pill stacking, `ApplyModeBehavior` sizing/docking,
  `KeepOnScreen`, `RefreshEdgeAndRedock`'s axis-flip restore.
- Forced-against-geometry caveats (accepted, per the user decision — the window keeps the
  taskbar's shape and clips):
  - Vertical forced on a vertical taskbar: 28 px columns in a `MaxWidth = thickness` window;
    `MinHeight = VerticalTaskbarMinHeight` (80) keeps the star-sized fill visible, overflow
    columns clip horizontally.
  - Horizontal forced on a bottom taskbar: 28 px rows under `MaxHeight = thickness`; more than
    about one row clips.

### 4. `CompactMetricColumn` template — `Styles/WidgetStyles.xaml`

A 90° mirror of `CompactMetricRow`, one column per metric:

```
┌────────────┐  width: content-driven, equal across metrics via
│ Claude Pro │        SharedSizeGroup (Grid.IsSharedSizeScope already set);
│            │        label ellipsized, MaxWidth = BarWidth
│     │      │
│     ▍      │  track: 6 px wide (row's Height=6 mirrored), BarWidth tall,
│     ▍      │  centered; fill bottom-anchored,
│            │  Height = PercentageWidthMultiConverter(remaining%, BarWidth)
│  72%   5h  │  value line: % (or money ValueText) left, "short" reset right
└────────────┘  — hidden when ShowNumericValues is off
```

- Same tooltip, stale handling (`⚠` before the label, fill opacity 0.45), unbounded-money
  collapse, `MetricBarColorConverter` inputs as `CompactMetricRow`.
- Panel: horizontal `StackPanel` — **no wrapping** (see decision 3). Cells separate via the
  existing `GapToMarginConverter` `Left` parameter on `CompactCellGap`; `BarsPerColumn` and
  `CompactColumnGap` do not apply to vertical bars.
- Layout needs no new derived math (no wrap cap): only the `SharedSizeGroup` keeps the columns
  aligned.

### 5. Compact section consumes the resolved value — `Views/WidgetWindow.xaml`

- The Compact `ItemsControl` gets the same Style-with-trigger pattern the Taskbar one already
  uses: default `CompactMetricRow` + vertical `WrapPanel`; `DataTrigger` on `IsBarVertical` swaps
  to `CompactMetricColumn` + horizontal `StackPanel`.
- A vertical skeleton variant (three placeholder columns) selected on `IsBarVertical`, mirroring
  the Taskbar section's pair, so `SizeToContent` keeps a stable window while loading.

### 6. Deskband — gate relaxation + vertical columns

- `WidgetViewModel.IsDeskbandAvailable(osSupported, primaryEdge, latched)` drops the
  `primaryEdge == Bottom` term → `osSupported && !latched`. The parameter stays (callers pass it;
  tests pin the new contract) or is removed with the call sites — prefer removing it entirely for
  a clean cutover.
- `SettingsViewModel.IsDeskbandEdgeBlocked` and the "Requires the taskbar at the bottom of the
  screen" hint in `SettingsWindow.xaml` are deleted.
- `Views/DeskbandWidgetWindow.xaml`: `ItemsControl` Style trigger on `IsBarVertical` swaps
  `CompactMetricRow` + 2-high `WrapPanel` ↔ `TaskbarMetricColumn` + horizontal `StackPanel`
  (no wrap; the taskbar strip's height constrains the column fill, `SizeToContent="Width"` grows
  the host sideways). Skeleton gets a vertical placeholder variant. Empty state unchanged.
- `TaskbarMetricColumn` in the deskband keeps its 3-letter `MetricLabelConverter` codes (28 px
  columns cannot fit names; consistent with Taskbar mode).
- **Edge source while docked**: the deskband lives on the *primary* taskbar, but
  `WidgetViewModel.TaskbarEdge` is refreshed from the floating window's monitor. Change
  `WidgetWindow.RefreshTaskbarEdge` to use `_edgeService.PrimaryEdge` while
  `EffectiveLayoutMode == Deskband` (the floating window is hidden then, so this cannot disturb
  floating layout; leaving Deskband re-detects per-monitor as today).

### 7. Settings UI — `Views/SettingsWindow.xaml`

- Widget tab, LAYOUT card, under the mode radios:

  ```
  Bar orientation:  ( ) Horizontal   ( ) Vertical   (•) Auto
  ```

  bound via `EnumToBooleanConverter` to `Config.BarOrientation`, same pattern as the mode radios.
- Hint: "Auto follows the taskbar: vertical bars when it's docked to the left or right, matching
  each layout's dock. Horizontal and Vertical force the axis everywhere; in Taskbar mode the
  docked window keeps the taskbar's shape, so an orientation forced against it can clip."
- Compact tab: extend the Bar Width hint — "the bar track's length: its width for horizontal
  bars, its height for vertical bars."

### 8. Docs

- `CHANGELOG.md`: new unreleased section — vertical bars in Compact/Deskband on a vertical
  taskbar, the orientation switch, Deskband allowed on vertical taskbars.
- `README.md`: layout bullets (Compact/Deskband/Taskbar) + the 2.2.0 "Vertical taskbar support"
  bullet's Deskband-fallback sentence.
- `docs/design.md`: "Widget Layout" section — describe the orientation switch and the column
  variant.

## Tests

- New `ResolveBarVertical` tests (pure static, no VM construction): 3 settings × 3 modes × 4
  edges, asserting Auto preserves today's combinations (Taskbar+Bottom → vertical columns,
  Taskbar+Left → horizontal rows, Compact/Deskband+Bottom → horizontal) and the new one
  (Compact/Deskband+Left/Right → vertical).
- `DeskbandAvailabilityTests`: `IsAvailable_follows_the_primary_edge` loses its premise — a
  non-bottom edge no longer makes `IsAvailable` false; repurpose it to assert that, and keep the
  latch/relay tests unchanged. OS support and the latch still block.
- `WidgetLayoutModeTests`: `IsDeskbandAvailable` loses the edge term and (per step 6) the
  parameter entirely — rewrite the edge fixtures (`…_primary_edge_is_bottom`,
  `…_but_primary_edge_is_not_bottom`) and the `NextLayoutMode` fixtures that encoded the edge
  in `deskbandSupported`.
- `SettingsViewModelResyncTests`: step 6 deletes `IsDeskbandEdgeBlocked` — update
  `MarkUnavailable_raises_property_changed_for_availability_and_latch`, which asserts it twice
  (once in its `changed` list).
- Existing suite must stay green (`dotnet test tests/AiMeter.Tests -c Release`); no behavior
  covered by current tests changes except the deskband gate.

## Manual checks

Rows 1–8 are this plan's. The rest carry over, still unexecuted, from
[0010](done/0010-vertical-taskbar-layout.md) and [0011](done/0011-vertical-taskbar-review-fixes.md).
0010's "Deskband comes back when the taskbar returns to the bottom" row and 0011's
"Deskband → left-taskbar fallback" row are superseded by rows 4–5: the bottom-edge gate this
plan removes was their trigger.

1. Left taskbar, Auto, each mode: Compact shows vertical columns; Deskband (if the shell can
   host it) shows vertical columns; Taskbar shows rows (unchanged).
2. Right taskbar mirror; top taskbar unchanged everywhere.
3. Force Horizontal and Vertical in each mode, including against geometry (Taskbar + bottom +
   Vertical; Taskbar + left + Horizontal) — confirm clipping is contained to the docked window.
4. Move the taskbar bottom → left → bottom at runtime: orientation follows without restart;
   Deskband detaches/reattaches with the floating Taskbar fallback in between.
5. Deskband on a Windhawk/ExplorerPatcher/StartAllBack vertical taskbar: attach succeeds and
   renders vertical columns, or the 10 s latch falls back to Taskbar with the Settings hint.
6. Money metrics (unbounded → collapsed track), stale metrics, `ShowNumericValues` off
   (value line hidden, columns shrink), custom labels ellipsize at `BarWidth`.
7. 1 / 4 / 8 metrics with numeric values on and off: vertical Compact grows rightward, never
   wraps; hover the controls with 1 metric (no resize jump).
8. 100 % and 150 % DPI.
9. Windows 10 with the taskbar on the left and right, at 100 % and 150 % DPI (0010).
10. Windows 10 with a vertical taskbar dragged very wide: the width cap holds (0010).
11. Windows 11 with a vertical taskbar from ExplorerPatcher, StartAllBack or Windhawk: edge
    detection and docking are correct (0010).
12. Windows 11 with ExplorerPatcher or StartAllBack at the **bottom**, in Deskband mode: the
    attach-timeout fallback lands the widget in exactly one place — floating, never both in the
    taskbar and floating (0010 + 0011 step 6).
13. Force an attach failure, then click the widget's layout button repeatedly: it cycles
    Taskbar ↔ Compact; Settings shows the latch hint with Deskband disabled (0011 step 1).
14. Restart Explorer — once attached, and again during the 10 s attach window: the widget ends
    up attached once, or floating if the attach fails, never missing (0010 + 0011 step 5).
15. Deskband → forced Taskbar fallback (e.g. a failed reattach after a taskbar move): the
    widget lands at `TaskbarDockTop`, or centred if none is saved, not in the bottom-left
    corner (0011 step 3).
16. Change the primary display from 100 % to 150 % without signing out, in Taskbar mode with a
    bottom and with a left taskbar: the dock thickness matches the taskbar (0011 step 2).
17. Two monitors with the taskbar on the left of the secondary one (0010).
18. An auto-hiding left taskbar (0010).

## Decisions

1. **Auto is per-mode adaptive**, not one global rule: Compact/Deskband align the bars *with*
   the taskbar axis; Taskbar mode keeps its *across-the-strip* geometry. This is the only reading
   that preserves every existing combination's look on upgrade.
2. **Uniform override** (user-confirmed): Horizontal/Vertical force the fill axis in every mode.
   The docked window's geometry stays edge-driven, so a forced mismatch clips — accepted and
   hinted in Settings rather than special-cased.
3. **Vertical Compact bars do not wrap.** Exact by-count wrapping needs a fixed column width;
   content-driven widths (required for full/custom labels) make a `WrapPanel` wrap point
   uncomputable. One horizontal run of columns mirrors `BarsPerColumn = 0`'s unbounded column;
   revisit with a fixed-width setting only if users ask.
4. **Deskband gate relaxed** (user-confirmed): the edge check was a fast filter, not the defense;
   the 10 s attach latch is. Vertical deskband reuses `TaskbarMetricColumn` (28 px, code labels)
   rather than a column-ified `CompactMetricRow` — it already solves bottom-anchored fills at
   strip height.
5. **No new converters**: `PercentageWidthMultiConverter` binds the vertical fill's `Height`;
   `GapToMarginConverter`'s `Left` parameter spaces the columns.

## Order

1 → 2 → 6 → 3 → 4 → 5 → 7 → 8. Steps 1–2 are pure and testable first; 6 (gate) early so Deskband
cases are reachable while testing the XAML work; 3 before 4–5 because it renames the trigger the
new sections copy; 7–8 last.
