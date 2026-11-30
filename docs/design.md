# AI Usage Monitor

## Design Document

**Version:** 1.0

## Overview

AI Usage Monitor is a lightweight Windows desktop application that
provides a real-time overview of AI service usage limits.

The application is designed to stay unobtrusive while remaining
instantly accessible. It consists of a small floating widget and a
system tray application that continuously monitors usage limits across
multiple AI providers.

The initial release focuses on Claude, but the architecture is designed
to support additional providers such as ChatGPT, OpenAI (API), Gemini, Grok,
OpenRouter, DeepSeek, Kimi, Cursor, GitHub Copilot, ZenMux, NeuralWatt,
and others.

## Goals

-   Lightweight background application
-   Minimal resource usage
-   Modern Windows UI
-   Always-visible usage information
-   Extensible provider architecture
-   Highly customizable dashboard
-   Consent-based update checks and in-place updates

## High-Level Architecture

``` text
+----------------------------+
|        Floating Widget     |
+----------------------------+

+----------------------------+
|       System Tray App      |
+----------------------------+

             │

+----------------------------+
|      Provider Manager      |
+----------------------------+

             │

   +---------+---------+
   |         |         |
 Claude   OpenAI   Gemini
 Provider Provider Provider

             │

      Usage Information

             │

+----------------------------+
|     Local Cache / Config   |
+----------------------------+
```

## Main Components

### 1. Tray Application

Responsibilities:

-   Start with Windows
-   Refresh providers periodically
-   Store cached data
-   Display notifications
-   Open Settings
-   Show/Hide widget
-   Manual Refresh
-   Single click opens the usage popup; right click opens the context menu

A single left click on the tray icon toggles a small usage popup anchored beside the taskbar:
every selected metric with its value and reset time, a refresh button, a gear that opens
Settings, and an update banner when a release is available. Double click is no longer bound -
the gear replaces it. The popup hides on Esc, on focus loss, on a second click, and before it
navigates.

Context menu:

``` text
Update to vX.Y.Z…   (only when available)
Settings
Launch at Windows startup
Check for updates…
Exit
```

### 2. Floating Widget

Properties:

-   Always On Top (optional)
-   Draggable
-   Snap to screen edges
-   Click-through mode (optional)
-   Acrylic / Mica background
-   Adjustable opacity
-   Remember position
-   Auto-hide support (future)

## Widget Layout

The widget can also be hidden entirely: turning off **Show the widget** (or choosing
**Hide widget** in the tray popup footer) enters tray-only mode, which hides both the floating
widget and the Deskband while remembering the selected layout.

Two layout modes, selected in Settings (or via the widget's own toggle button/context menu):

**Compact** — a free-floating, draggable strip of thin bars, one row per metric:

``` text
┌───────────────────────────────────┐
│ Claude Session   ████████░░  74%  5h  │
│ Claude Weekly    ██████████  100% Week│
│ OpenCode Rolling ████░░░░░░  42%  2d  │
└───────────────────────────────────┘
```

Each row shows the metric name, a quota-fill bar (colored by remaining %), the remaining
percentage, and a short reset countdown (`5h`, `2d 3h`).

A **Bar orientation** setting (Horizontal / Vertical / Auto, default Auto) controls the fill
axis in every layout. Auto follows the taskbar's dock: on a left or right taskbar the Compact
bars turn vertical — one narrow column per metric with the label on top, a 6 px-wide track
whose fill grows upward, and the percentage/reset line beneath — while a bottom or top taskbar
keeps the rows. Horizontal and Vertical force the axis everywhere; in Taskbar mode the docked
window keeps the taskbar's shape, so a forced mismatch clips.

**Taskbar** — docks to the bottom of the work area at taskbar height, one narrow
vertical-fill column per metric, growing horizontally as metrics are added:

``` text
┌────┬────┬────┬────┐
│CSE │CWK │OCR │OCW │
│▓▓▓▓│▓▓▓▓│░░▓▓│▓▓▓▓│
│   ▏│   ▏│   ▏│   ▏│
└────┴────┴────┴────┘
```

Each column shows a 3-letter metric code, a bottom-up quota-fill bar, and a thin
time-until-reset sliver hugging its right edge; percentage and reset time appear on hover via
tooltip. `Left` is user-draggable horizontally; the dock's `Top` and height are recomputed
from the taskbar's detected thickness.

When no provider is logged in at all, both modes replace the metrics with a single
"Log in required" surface (a lock glyph, plus text in Compact) that opens Settings on click.

### Color States

    Remaining Color
  ----------- ----------
     75--100% Green
      50--75% Blue
      25--50% Orange
      10--25% Red
       0--10% Dark Red
      Unknown Gray

## Claude Metrics

-   Claude Messages
-   Claude Max Usage
-   Claude Fable Usage

## Customization

Users can:

-   Select which metrics are visible
-   Reorder metrics
-   Choose Compact or Taskbar layout
-   Resize widget
-   Adjust opacity
-   Toggle labels, timers, icons, and percentages
-   Choose theme and accent color

Example:

``` text
✓ Claude Messages
✓ Claude Max
✓ Claude Fable
☐ GPT-4
✓ GPT-5
☐ Gemini Flash
✓ Cursor Fast
```

## Settings window

`SettingsWindow` is a 900×620 sheet in two columns, not a tabbed dialog. The left column is a
236 px index: a search box, then the twelve sections in order — Appearance, Text, Layout,
Compact bars, Metrics shown, Behavior, Colors, Alerts, Updates, Accounts, Diagnostics,
Uninstall. The right column holds one scrollable sheet where every setting is a row: label
and hint on the left, its control (a switch, a segmented control or a slider field) on the
right. Clicking an index entry scrolls the sheet to that section, and scrolling the sheet
moves the highlight in the index; the search box filters both the index and the sheet to the
sections whose text matches, with an empty-state hint when nothing does. The footer moves
into the right column under the sheet and holds the unsaved-changes dot and **Cancel** /
**Save**, with the discard/keep-editing confirm bar overlaid there when the window closes
dirty.

Settings previews every change on the widget immediately. The window runs inside an edit
session: **Save** commits the preview and writes it to disk, while **Cancel** (or closing
without saving) restores the committed values. Metric visibility, labels and colors are
part of the preview too, so the widget updates per keystroke. Launch at Windows startup is
a draft until Save; account sign-in stays immediate because it is an action, not a
preference.

Uninstall is rendered last and separated by a red-tinted title. It holds one row — label,
hint and a destructive-styled button, with the `DangerButton` keyed style in
`SettingsStyles.xaml` — plus a status hint row that stays collapsed until `Uninstall()`
reports a pre-exit failure, because the view model has no other error surface. The
confirmation is a small themed `UninstallConfirmWindow` whose removal list is built from
`IUninstallService.BuildPlan()`; on confirm the view model calls `Uninstall()` and then
`Application.Current.Shutdown()`. Nothing is deleted in-process: `Uninstall()` removes the
Run value, writes `%TEMP%\aimeter-uninstall.cmd` and starts it detached, and that batch waits
for the app's pid, kills leftover WebView2 children, wipes `%AppData%\AiMeter` with a bounded
retry, runs every live `unins*.exe` (`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`) or deletes
the exe, writes `%LOCALAPPDATA%\AiMeter-uninstall.log` and shows a report dialog if the wipe
kept failing, then deletes itself.

## First launch wizard

A first run is detected by a missing `settings.json`: `SettingsManager` sets
`AppConfig.OnboardingCompleted` to false, while an existing file from an older version
deserializes to true and never triggers the wizard. `App.OnStartup` starts the providers
and tray icon, then either shows the wizard or initialises `WidgetHostManager` as usual.

The wizard (`OnboardingWindow`, created on demand by `OnboardingService`) has four steps:

1. **Start** — a short description of the app.
2. **Sign in** — one `AccountRowViewModel` per provider, produced by the same
   `AccountRowFactory` used by Settings. **Next** enables once any provider is signed in;
   **Skip for now** is always available.
3. **Customize** — layout cards bound to `Config.WidgetLayoutMode`, colour-style options
   bound to `Config.BarColorMode`, and a launch-at-startup draft. Choices write to `Config`
   immediately and the now-visible real widget is the preview. This is where
   `WidgetHostManager.Initialize()` runs when startup deferred it.
4. **Rename bars** — the shared `MetricOptionsEditor` over metric rows built from
   `MetricOption.FromConfig`, with write-through to `Config` and the latest value shown per
   row. With no metrics yet it waits 20 seconds and then points to Settings → Metrics.

The whole wizard owns one edit session. **Finish** — or closing the window (X) — commits
that session, marks onboarding completed, applies the launch draft, ensures the widget host
is initialised and saves. `App` then shows a tray tip. Back never reverts choices because
the session spans the whole wizard. Settings → Behavior → **Run setup again** opens the same
wizard with the current values; if Settings has unsaved changes it asks first.

## Provider Architecture

``` csharp
public interface IProvider
{
    string Name { get; }

    Task<IReadOnlyList<UsageMetric>> GetMetricsAsync();
}
```

## Refresh

-   Automatic refresh every 60 seconds
-   Manual refresh
-   Cached values displayed while refreshing

## Notifications

Configurable notifications for:

-   Low remaining quota
-   Quota exhausted
-   Quota reset

## Technology Stack

-   .NET 9
-   WPF
-   MVVM
-   Dependency Injection
-   JSON configuration
-   Local encrypted credentials

## Future Enhancements

-   Multiple widgets
-   Historical charts
-   Usage trends
-   Multiple accounts
-   Cloud sync
-   Plugin marketplace
-   Compact tray popup
-   **ChatGPT provider** — track ChatGPT Plus/Pro usage limits alongside Claude and OpenCode.
-   **Reorder metrics** — user-set ordering of metrics in the widget (up/down or drag).
-   **Self-contained installer** — see `docs/plans/done/0001-taskbar-mode-docking-installer-design.md`
    for details (bundles the .NET runtime so no network access is needed at install time).

### Delivered

-   **Compact multi-column bars** — configurable bars-per-column that wraps overflow into
    additional columns; plus per-widget bar-width and cell-gap sliders.
-   **Font size setting** — customizable widget text size (Compact rows, Taskbar column
    labels/numbers, the latter clamped to the docked column height).
-   **Font family setting** — choose the widget font from the bundled Ubuntu and Ubuntu Mono
    families or any installed font. Consolas stays the default, tabular numerals keep numbers
    steady, and Compact row heights follow the selected face's line spacing.
-   **Hide numeric values toggle** — drops the always-visible percentage/reset text in both
    layouts, leaving just the name/code and the quota-colored bar; full numbers remain on hover.
-   **Per-metric custom label** — override a metric's displayed name (Compact mode).
-   **Per-metric color customization** — user-chosen bar colors, falling back to the
    quota-threshold palette when set to "Auto".

## Design Principles

-   Minimalistic
-   Fast
-   Extensible
-   Provider-independent
-   Fully customizable
