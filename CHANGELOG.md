# Changelog

All notable changes to AiMeter are documented in this file.

## [2.3.0] - 2026-11-30

### Added
- **Widget font family** — Settings → Text now offers every installed font plus Ubuntu and
  Ubuntu Mono bundled with AiMeter, applied live across Compact, Taskbar and Deskband.
  Consolas remains the default, tabular numerals keep values steady, and labels stay aligned
  in any font.
- **Vertical bars in Compact and Deskband** — on a taskbar docked to the left or right,
  Compact and Deskband now render one narrow vertical-fill column per metric instead of a
  horizontal row. A new **Bar orientation** setting (Horizontal / Vertical / Auto, default
  Auto) forces the fill axis in every layout, including Taskbar mode.
- **First-launch setup wizard** — a four-step Start → Sign in → Choose bars → Customize flow
  on the first run. It signs into Claude, OpenCode and Mistral, shows current values while
  bars are selected and renamed, and previews the layout, colour style, widget and background
  opacity on the real widget, saving everything on Finish. Closing the window keeps the
  choices made so far. The wizard can be reopened from **Settings → Behavior → Run setup
  again**.
- **Tray usage popup** — a single left click on the tray icon opens a compact popup with
  every selected metric, remaining values and reset times, stale markers, a refresh button,
  a gear that opens Settings, and an update banner when a newer release is available.
- **Tray-only mode** — the new **Show the widget** setting (and the popup footer's **Hide
  widget** action) hides the floating widget and the Deskband so the tray popup is the only
  usage surface. The popup's **Show widget** action restores the selected layout.
- **Uninstall AiMeter in the app** — the bottom of Settings gains a danger zone whose
  **Uninstall AiMeter** button removes the Claude and OpenCode logins, the saved Mistral key,
  logs, settings, cache and update state, the autostart entry, the shortcuts, the
  Add/Remove-Programs entry and the program files, after a confirmation that lists what will
  go. The app exits first and the cleanup runs afterwards, so nothing is deleted while the
  app still holds it open.

### Changed
- **Settings window redesigned** — Settings is a searchable master-detail sheet instead of
  four tabs: an index of the twelve sections (Appearance, Text, Layout, Compact bars, Metrics
  shown, Behavior, Colors, Alerts, Updates, Accounts, Diagnostics, Uninstall) with a search
  box on the left, and one scrollable sheet where every setting is a row — switches,
  segmented controls and sliders — with the unsaved-changes dot, Cancel/Save and the confirm
  bar in the footer under it. Bindings, live preview and the Save/Cancel rule are unchanged.
- **Tray menu trimmed** — the tray icon's right-click menu no longer offers **Show Widget**
  or **Hide Widget**; use the popup footer or **Settings → Layout** instead.
- **Double click removed** — the tray icon's single left click now toggles the usage popup;
  Settings is reached through its gear or the context menu.
- **Deskband on a vertical taskbar** — Deskband is no longer disabled when the primary taskbar
  is not at the bottom. On a left or right taskbar it attaches there and shows vertical bars;
  the 10-second attach guard still falls back to Taskbar if the shell cannot host it.
- **Settings preview and Save/Cancel** — every setting now previews on the widget live and is
  written only when **Save** is pressed. **Cancel**, or closing the window and discarding,
  restores the values from when Settings opened. Launch at Windows startup follows the same
  rule, and closing with unsaved changes asks instead of silently keeping them.

### Fixed
- **Abandoned settings no longer become permanent** — closing Settings without saving no
  longer leaves preview values in memory for the next unrelated save to write.
- **Tray popup tooltips no longer show tofu** — the Refresh and Settings tooltips inherited
  the button's Segoe Fluent Icons font, so their labels rendered as empty boxes. The icon
  font now applies to the glyphs only, and the tooltips use the popup's UI font.
- **Buttons stayed light-themed in places** — the buttons rode on WPF's default chrome,
  which ignores the custom background when disabled (a disabled **Save** turned into a pale,
  low-contrast box) and paints default light chrome when a button sets no background
  (**Use this copy**). One shared dark button style now covers Settings, Onboarding and the
  Update window, with hover, pressed and disabled states that stay in the dark theme.
- **Ghost entries in Alt+Tab** — the hidden WebView2 host windows behind the Claude and
  OpenCode sign-in, and the Deskband window after the shell re-parents it into the taskbar,
  still showed up in Alt+Tab as empty entries because `ShowInTaskbar = false` alone does not
  exclude a window from the switcher. They are now tool windows (`WS_EX_TOOLWINDOW`), so
  Alt+Tab lists only the real AiMeter windows.

## [2.2.0] - 2026-11-30

### Added
- **Mistral support** — two bars for the monthly allowances every paid Mistral plan has:
  Included API usage and Vibe Code usage, with spend/limit text and reset dates. The data
  comes from the documented `GET /v1/billing/budget` endpoint using a standard API key (no
  Enterprise Admin key). The key is validated when saved and stored DPAPI-encrypted in
  `%AppData%\AiMeter\mistral.key`.
- **Vertical taskbar support** — the Taskbar layout now detects which screen edge the taskbar is
  docked to. On a left or right taskbar it switches to a vertical layout: one row per metric,
  as wide as the taskbar, with the quota fill running left to right and the reset countdown
  dropped on a narrow taskbar (it stays in the tooltip). A taskbar at the top uses the
  horizontal layout flipped. The docked position is remembered per axis, so moving the taskbar
  between a horizontal and a vertical edge keeps both offsets. Deskband now falls back to
  Taskbar when the taskbar is not at the bottom or fails to attach, and the option is disabled
  in Settings with a hint while the taskbar is elsewhere.

## [2.1.0] - 2026-11-19

### Added
- **App version in every log line** — entries now read
  `2026-11-19 05:34:26 [v2.1.0+1de1699] [Warning] [AiMeter.Providers.OpenCodeProvider] …`
  (version plus short source revision), so a log pasted from another machine identifies the
  build that produced it.
- **Offline-safe last known values** — when a provider fetch fails, AiMeter now keeps the last
  successful bars instead of blanking the widget. They are shown with a dimmed fill, an
  amber `⚠`, and a hover tooltip with the data's age. The snapshot is persisted to
  `%AppData%\AiMeter\cache.json` and restored on restart, then cleared by the next successful
  refresh or by logout / session expiry / no subscription.
- **Open logs folder** — Settings → General → Diagnostics now has a button that opens
  `%AppData%\AiMeter\logs` in Explorer, creating the folder if needed.
- **Updates** — AiMeter checks GitHub Releases for a newer stable build (~15 s after launch,
  then daily), notifies from the tray, and downloads plus installs `AiMeter.exe` only after
  **Download & install** is pressed. The download is verified by SHA-256 and the embedded
  version; the previous exe is kept as `AiMeter.exe.old` until the new build starts, and a
  failed replace rolls back. Manual check from the tray menu or Settings → General → Updates.
  **Later** hides the notification for 24 hours; **Skip this version** keeps that release
  off the tray until a manual check re-surfaces it as skipped.

### Changed
- **Monospaced widget text** — the widget and Deskband now use Consolas, so the two-letter
  metric labels line up in Compact, Taskbar and Deskband layouts.

### Fixed
- **Stuck after the hidden browser fails to start** — AiMeter no longer waits forever when
  the embedded browser hangs on startup; it gives up after 30 s and retries on the next poll.
- **OpenCode usage after the console redesign** — the OpenCode Console's pages are now an
  empty client-rendered shell, so AiMeter no longer reads them. It calls the console's own
  JSON API instead (`/console/api/user/workspaces`, then `/console/api/go/status` for the
  first non-blocked workspace) and reads the 5-hour, weekly and monthly Go meters with their
  reset times. Metric names are unchanged, so saved selections, labels and colors still apply.
- **Crash when opening the update window** — its progress bar no longer tries to write back
  to the read-only download progress.
- **Crash when showing the stale-data tooltip** — the tooltip used an invalid nested binding.

## [2.0.2] - 2026-11-19

### Fixed
- **OpenCode rolling (5-hour) limit missing** — the console renamed the 5-hour meter's
  accessible name from `Rolling Go usage` to `5-hour window Go usage`, and the provider only
  matched the old label, so it dropped that meter while Weekly and Monthly kept working. Both
  labels now map to `OpenCode Rolling`, preserving saved selections, labels and colors.
- **Bar color stale after a reset** — the bar's color was bound to the whole metric object, so
  WPF never re-ran the color converter when a poll changed the remaining quota: the fill
  updated but a red bar could stay red at 100% until the next clock tick. The converter now
  binds each input (remaining %, mode, clock, reset time, window, custom color) directly, so a
  refresh repaints immediately.

## [2.0.1] - 2026-11-03

### Fixed
- **OpenCode usage after the console redesign** — Go usage moved to the per-workspace
  *Activity ▸ My usage* page (`/console/{workspace}/activity/overview`) and `/console/go` no
  longer loads `/api/go/status`, so OpenCode showed *Error Fetching*. AiMeter now finds your
  workspace from `/console` and reads the Rolling/Weekly/Monthly meters (percent used and
  reset times) that the page renders. It waits for the Go card to finish loading, so a slow
  page is no longer mistaken for *No active Go subscription*. The old org-switching and
  legacy `/workspace/…/go` fallbacks were removed.
- **Deskband clipping** — the in-taskbar band was sized from a fixed per-column estimate, so
  long labels or reset times (e.g. `13d 17h`) were cut off at its right edge. It now sizes
  itself to the measured content and follows it as the countdowns change.

## [2.0.0] - 2026-10-18

### Added
- **Deskband mode** — a third layout that embeds the widget *inside* the Windows 11 taskbar
  (a real taskbar-resident child window, via `Deskband11Lib.Wpf`), alongside Compact and
  Taskbar. It renders the Compact look — label, colored bar, % and reset — with **two rows per
  column**, wrapping into extra columns to the right, and stays clear of the Start button, app
  buttons and the notification area. Switch with the widget's *Switch Layout* command
  (Compact → Taskbar → Deskband) or in Settings ▸ Widget ▸ Layout. Requires Windows 11 24H2
  (build 26100) or later; the option is disabled with a hint on older systems. Explorer
  restarts, DPI changes and monitor disconnects are recovered automatically.
- **Progressive and Pace bar coloring** (Settings ▸ General ▸ Colors) — replaces the fixed
  green/yellow/red thresholds for uncustomized bars:
  - **Progressive** — a smooth color gradient from remaining percentage (dark red → red →
    orange → yellow → blue → green).
  - **Pace** — color by remaining *quota* versus remaining *time* to reset: green while usage
    is behind the clock, blue on pace, red once it is running ahead.
  - **Threshold** stays the default (unchanged look), and per-metric custom colors still
    override all three modes.
- Optional self-contained installer variant (`installer/aimeter-full.iss`).

### Changed
- **Now targets .NET 10** (`net10.0-windows10.0.26100.0`, Windows 11 24H2+). The installer
  prerequisite check moved from the .NET 9 to the .NET 10 Desktop Runtime.
- **Releases ship as a single `AiMeter.exe`** — the framework-dependent single-file publish
  bundles the WebView2 native loader (auto-extracted on first run), so there are no loose
  dependency files to keep beside the app. The self-contained single exe is available as an
  optional build.

### Removed
- **Windows 10 support** — Windows 11 24H2 (build 26100) or later is now required.

## [1.2.1] - 2026-09-25

### Added
- **Account status notes** — the OpenCode row in Settings ▸ Accounts now says why no bars
  appear, e.g. "Logged In · No active Go subscription" (orange), or "Usage unavailable (see
  log)", instead of a plain green "Logged In" with nothing on the widget.

### Fixed
- **OpenCode usage stopped loading** — opencode.ai moved its dashboard to the new OpenCode
  Console, and `/go` became a public marketing page, so the provider never found a workspace
  and reported nothing. Usage is now read from the console's own `/api/go/status` response
  (captured from the logged-in page, so the site applies its own auth), with a fallback to the
  old per-workspace page for plans that only exist there. If the console's selected org has
  no plan, the user's other orgs are checked and the one with the plan is kept selected.
- **OpenCode login reported success without logging in** — the login window accepted any
  cookie as proof. It now logs into the Console first (success only once a console page past
  the login screen is reached), then the original opencode.ai sign-in for the legacy page.
- **Metrics from a provider logged into later stayed hidden** — once the first poll filled the
  metric selection (e.g. with Claude's metrics), a newly logged-in provider's metrics were
  left unchecked, off the widget. Metrics seen for the first time are now selected once;
  ones you've unchecked stay unchecked. Existing settings keep their choices per provider.
- **Login/logout now refreshes immediately** instead of waiting up to a full polling interval.

## [1.2.0] - 2026-07-27

### Added
- **Compact-mode customization**: the bars layout is now configurable in Settings ▸ Appearance.
  - **Multi-column bars** — set how many bars stack in one column; once a column is full the
    remaining metrics wrap into a second column, then a third, and the widget grows sideways.
  - **Bar width** and **cell gap** sliders to make each row wider/narrower and looser/tighter.
  - **Column gap** slider controlling the spacing between wrapped bar columns.
- **Font size** setting — scales the widget text (Compact rows, and Taskbar column
  labels/numbers within a clamp so the docked column can't overflow).
- **Hide numeric values** toggle — drops the always-visible % and reset text in both layouts,
  leaving just the label/code and the colored bar; the full numbers stay available on hover.
- **Per-metric custom label** — override a metric's displayed name in Compact mode from
  Settings ▸ Metrics Shown (Taskbar keeps its auto 3-letter code).
- **Per-metric color** — pick a bar color per metric (or "Auto" to keep the quota-threshold
  palette) from Settings ▸ Metrics Shown; applies in both layouts.
- **Claude Extra Usage money metric** — tracks Claude's pay-as-you-go spend limit ("Claude Extra
  Usage") with 30-day reset calculation and `CEU` taskbar code. Shows `$used / $limit` (with a
  proportional bar) on the standard "Limited" plan; on an "Unlimited" plan (no monthly cap) it
  shows the prepaid balance left instead of a meaningless percentage, with no bar.
- **Game mode**: while a borderless-fullscreen app (a game) is in the foreground on the
  widget's own monitor, the widget automatically becomes click-through — it stays visible
  and on top, but the mouse passes straight through it to the game underneath instead of
  being captured by the widget. Reverts the instant a normal window regains focus, driven by
  the same foreground-change hook that already re-asserts topmost.

### Changed
- **Settings window reorganized into tabs** (Widget · Compact · Metrics · General) so the
  growing list of options no longer stacks into one long scroll; the window is now a more
  focused size with dark-themed tabbed navigation.

### Fixed
- **Claude session status persistence** — fixed issue where background API requests executed against
  a stale `/login` page context returned `401 Unauthorized` and prematurely wiped active login status.
- **Dynamic custom label width** — Compact mode metric row labels now automatically resize to fit
  configured custom label text instead of clipping against a hardcoded 76px boundary.
- **Claude Extra Usage showing the wrong remaining %** — `monthly_limit`/`used_credits` are minor
  units scaled by the payload's `decimal_places` (not already dollars), and `spend.limit` is an
  `{amount_minor, exponent}` object, not a bare number; both were misread, so a computed fallback
  then silently overwrote the correct server-reported percentage. A 76%-used account was showing
  99% remaining instead of ~24%.

## [1.1.0] - 2026-07-16

### Added
- **Taskbar mode**: a new layout that docks the widget flush against the physical bottom of
  the screen — overlapping the taskbar the same way Compact mode already could, rather than
  floating just above it — sized to match its detected thickness. One narrow vertical-fill
  column per metric shows a 3-letter code, the quota fill, the remaining percentage, a
  time-until-reset sliver, and a compact reset countdown (`3.3h`, `5.2d`) all at rest; the
  full metric name and verbose reset time are one hover away via a dark-themed tooltip.
  Horizontal dragging repositions it; switching back to Compact restores free-floating
  behavior.
- **"Log in required" empty state**: once the first poll completes, if no provider is logged
  in at all, the widget shows a single call-to-action instead of per-provider error tiles;
  click it to open Settings.
- Inno Setup installer (`installer/aimeter.iss`) — per-user, no admin/UAC, installs to
  `%LocalAppData%\Programs\AiMeter`, with optional launch-at-startup/desktop-shortcut tasks
  and automatic .NET 9 Desktop Runtime / WebView2 Runtime prerequisite checks.

### Removed
- The Detailed (circular ring) layout is gone — Compact already showed the same information
  more space-efficiently. `WidgetLayoutMode` now has two values, `Compact` and `Taskbar`;
  the setting is stored under a new JSON key (`LayoutMode`) so upgrading users land on
  `Compact` instead of the old numeric value being reinterpreted as `Taskbar`.

### Fixed
- Alt+Tab no longer shows ghost entries for the Settings/Auth windows: dark-title-bar setup
  now runs on `SourceInitialized` (after `Show()` naturally creates the HWND) instead of
  forcing HWND creation from the constructor.
- Tooltips throughout the widget now use a dark theme matching the rest of the UI instead of
  WPF's default light chrome.

## [1.0.1] - 2026-07-11

### Fixed
- Widget no longer flickers or drops behind the taskbar when the taskbar is clicked, the
  Start menu is opened, or another window is focused. The widget is now a true
  non-activating tool window (`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`), stays out of Alt+Tab,
  and re-asserts its topmost position immediately on any foreground change instead of
  relying on a polling timer.
- Text inside the circular progress rings is now properly centered (value and `%` share a
  single `TextBlock` with tuned line-height instead of a `StackPanel`, which visually
  skewed the center).
- Text is crisp instead of blurry/"floating" on 4K and other high-DPI displays: the app now
  declares Per-Monitor-V2 DPI awareness via an application manifest, and the widget uses
  layout rounding and ClearType text rendering.
- The widget can now be dragged flush against the screen edge. The drag-to-screen clamp
  previously measured the whole window, including its transparent drop-shadow margin,
  which always left a ~6px gap at the edge.
- Usage metric updates now flow through data binding instead of replacing/recreating the
  bound UI elements on every poll, removing a source of visual jank on refresh.

## [1.0.0] - 2026-07-11

First public release of AiMeter — a Windows system-tray widget that keeps your AI usage
limits visible at a glance.

### Added
- **Providers**: Claude (claude.ai session/weekly limits) and OpenCode (opencode.ai Go
  rolling/weekly/monthly usage).
- **Floating widget**: Detailed (rings) and Compact (bars) layouts, always-on-top,
  draggable, can sit over the taskbar, hover-reveal controls, live reset countdowns.
- **Settings**: per-provider account login via an embedded browser, metric selection,
  adjustable opacity, alerts (low/exhausted/reset), launch at Windows startup, and staying
  above borderless-fullscreen games.
- System tray app with show/hide widget, open settings, refresh, and exit.
