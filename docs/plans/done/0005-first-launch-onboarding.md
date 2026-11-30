# First launch: Start → Sign in → Customize → Rename bars — plan

**Date:** 2026-11-20
**Status:** Implemented 2026-11-30 — commits `7e3cb4d`, `0e4b208`, `bea954b`, `6907f20`.
The manual checks below are not done; they remain for the user.
**Depends on:** `0007-settings-preview-save-cancel.md` (edit session, live metric
options). Can be built without it by applying changes directly, but then Back/close cannot
undo the Customize step.
**Out of scope:** onboarding for providers added in later versions; in-app tutorial overlays.

## Overview

A new user today gets a widget that says "Log in required" and has to find Settings on their
own. This plan adds a four-step setup window that runs once on first launch:

1. **Start** — what AiMeter does, one button to begin.
2. **Sign in** — log into Claude and/or OpenCode.
3. **Customize** — pick the widget layout and colour style, with the real widget previewing
   each choice.
4. **Rename bars** — choose which bars to show, rename them, pick colours, using the live
   values just fetched.

It can be re-run later from Settings → General.

## Where things stand

- No first-run detection. `SettingsManager` silently creates defaults when `settings.json` is
  missing.
- `App.OnStartup` starts the provider manager, initialises the widget host, creates the tray
  icon. The widget shows the empty state (`WidgetViewModel.IsEmptyState`), and clicking it
  opens Settings.
- Login lives in Settings → General → Accounts as `AccountRowViewModel` rows (button, status,
  hint); after a login they call `IProviderManager.RefreshAsync()`.
- Layout and colour choices are `Config.WidgetLayoutMode` / `Config.BarColorMode`; the
  widget host reacts to `WidgetLayoutMode` live.
- Bar renaming is the Metrics tab: an `ItemsControl` over `SettingsViewModel.MetricOptions`
  with checkbox, label box and colour combo, defined inline in `SettingsWindow.xaml`.

## Decisions

| # | Decision |
|---|----------|
| D1 | First run = `settings.json` did not exist when the app started. Persist completion as `OnboardingCompleted` (runtime state, not a user setting). |
| D2 | Upgrade safety: `OnboardingCompleted` defaults to **true** in `AppConfig`. A settings file from an older version has no such key, deserializes to true, and the wizard never appears for existing users. Only when no file exists does `SettingsManager` set it to false. |
| D3 | The widget is not shown during Start and Sign in; it appears at Customize, where it acts as the preview. A blank "Log in required" widget next to the wizard adds nothing. |
| D4 | Sign in can be skipped ("Skip for now"). Then Rename bars shows "Sign in to see your bars" and Finish. |
| D5 | Closing the window (X) at any step = finish: keep sign-ins, **keep** the Customize/Rename choices made so far (Commit), mark completed. Nobody wants to be asked again on next launch. The window says on step 1: "You can run this again from Settings." |
| D6 | Back is allowed on every step. Sign-ins are not undone by Back. |
| D7 | Re-run: Settings → General → **Run setup again**. Starts at step 1, shows current values; the wizard is skipped in no other case. |
| D8 | The bar editor (checkbox, label, colour) is extracted into one `MetricOptionsEditor` user control used by both Settings → Metrics and the wizard, so they cannot drift. |
| D9 | After Finish: show a tray notification "AiMeter is in your tray. Click the icon for details." so the user knows where the app went. |
| D10 | Customize pre-selects **Compact**, the existing default layout (confirmed 2026-11-20). |
| D11 | Step 2 lists every provider as a card. With only two (Claude, OpenCode) there is nothing to collapse under "More services". (Review 2026-11-30, resolves the former open question.) |

## Flow

```mermaid
flowchart LR
    S[1 Start] --> L[2 Sign in]
    L -- signed in --> C[3 Customize]
    L -- Skip for now --> C
    C --> R[4 Rename bars]
    R -- Finish --> D[Commit, OnboardingCompleted = true, widget shown, tray tip]
    S & L & C & R -- X --> D
```

## Steps in detail

### Window shell — `Views/OnboardingWindow.xaml(.cs)` (new)

- 560 × 520 DIP, centred, no resize, dark (`#1C1C1E`), dark title bar, app icon. Same
  `SettingsStyles.xaml` cards and buttons so it matches Settings.
- Top: step indicator "Start · Sign in · Customize · Rename bars", current step highlighted,
  completed steps with a check.
- Body: a `ContentControl` bound to the current step VM, one `DataTemplate` per step.
- Footer: **Back** (hidden on step 1), primary **Next** / **Finish**, and on step 2 a text
  button **Skip for now**.
- Not a singleton: created on demand by a factory (`AddTransient`), closed for real at the
  end.

### View model — `ViewModels/OnboardingViewModel.cs` (new)

- `Steps` (4 step VMs), `CurrentIndex`, `CurrentStep`, `CanGoBack`, `NextText`
  ("Get started" / "Next" / "Finish"), `CanGoNext`.
- On construction: `ISettingsManager.BeginEdit()`.
- `Finish()` (also used by X): `CommitEdit()`, set `OnboardingCompleted = true`, `Save()`,
  ensure the widget host is initialised and visible, raise `Finished` so `App` can show the
  tray tip.
- Moving forward to step 3 calls `WidgetHostManager.Initialize()` if it was deferred (D3).

### Step 1 — Start

App icon, "AiMeter shows how much of your Claude and OpenCode limits you have left, right on
the taskbar.", three one-line bullets (see your limits at a glance · get a warning before you
run out · works offline with the last known values), primary **Get started**.

### Step 2 — Sign in

- Reuses the `Accounts` collection pattern: one `AccountRowViewModel` per provider with the
  same factory and `RefreshNow` callback as Settings. Build the list in one shared place
  (e.g. an `AccountRowFactory`) instead of duplicating the two `new AccountRowViewModel(...)`
  calls from `SettingsViewModel`.
- Card per provider: name, one-line hint, **Sign in** button → status "Signed in ✓" (or the
  amber `StatusNote`).
- **Next** is enabled once at least one provider is signed in; **Skip for now** is always
  available.
- The auth windows are shown with `Owner = onboarding window` so they centre on it and stay
  on top of it (add an optional `owner` parameter to the factory).

### Step 3 — Customize

- Three selectable cards for layout: **Compact** (floating bars), **Taskbar** (docked above the
  taskbar), **Deskband** (inside the taskbar; disabled with the 24H2 note when unsupported).
  Each card has a small drawn illustration (XAML shapes, no screenshots) and one line of text.
  Default selection: the current `Config` value, which is Compact on a fresh install (D10).
- Colour style: the three `BarColorMode` options as a segmented control with a single
  example bar showing the effect.
- **Launch at Windows startup** checkbox, default on (applied on Finish via the same draft
  rule as Settings).
- Every choice writes to `Config` immediately; the real widget, now visible, is the preview.
  Back from step 3 to step 2 does not revert (the edit session covers the whole wizard).

### Step 4 — Rename bars

- `MetricOptionsEditor` bound to a `MetricOptions` collection built the same way as in
  Settings (shared helper), with live write-through to `Config` + `RefilterMetrics()`.
- Each row additionally shows the current value (e.g. "68% left") so the user knows which
  bar is which before renaming it.
- Waiting state: signed in but `KnownMetricNames` still empty → spinner "Fetching your
  limits…". After 20 s without metrics: "Your limits haven't loaded yet. You can rename bars
  later in Settings → Metrics." and **Finish** stays enabled.
- Not signed in (skipped step 2): "Sign in to see your bars" with a **Back to sign in** link.

### Extract `MetricOptionsEditor` — `Views/Controls/MetricOptionsEditor.xaml` (new)

Move the Metrics tab's `ItemsControl` + empty hint into a `UserControl` with
`ItemsSource` and `ColorPresets` dependency properties. Move `ColorPresets` out of
`SettingsViewModel` into a static `ColorPreset.Defaults`. Settings → Metrics then hosts the
control with no behaviour change.

### First-run detection and startup — `SettingsManager`, `App.xaml.cs`

- `AppConfig`: `[property: RuntimeState] bool _onboardingCompleted = true;`
- `SettingsManager.Load()`: if the file does not exist, set
  `Current.OnboardingCompleted = false` (and do not write the file yet; Finish does).
- `App.OnStartup`:
  - start providers and the tray icon as today;
  - if `!OnboardingCompleted`: skip `WidgetHostManager.Initialize()` (the wizard calls it at
    step 3 or on Finish), create and show `OnboardingWindow`;
  - otherwise unchanged.
- `TrayViewModel`: while the wizard is open, left click / Settings activate the wizard
  instead of opening Settings or the flyout, so the user cannot open two editors on the same
  edit session.
- The widget's empty-state click and the flyout's **Sign in** button: when onboarding has
  been completed but no provider is signed in, open Settings → General (unchanged).

### Settings → General → "Run setup again"

Button in the GENERAL card. Hides Settings (discarding its open edit after the usual
confirm), then opens the wizard on step 1 with current values.

### Docs

README "Getting started" rewritten around the wizard; `docs/design.md`; `CHANGELOG.md`;
`docs/index.html` getting-started copy; new screenshots of steps 2–4.

## Tests

- `SettingsManagerFirstRunTests`: no file → `OnboardingCompleted == false`; file without the
  key → true; file with `false` → false.
- `OnboardingViewModelTests`:
  - navigation: Back hidden on step 1; Next disabled on step 2 until a fake session reports
    signed in; Skip moves to step 3;
  - Finish commits the edit, sets `OnboardingCompleted`, saves, raises `Finished`;
  - X (Finish path) at step 1 also marks completed;
  - Rename step waiting → timed-out state using a fake `TimeProvider`.
- `MetricOptionsEditor` extraction: existing `SettingsViewModelCustomizationTests` still pass
  unchanged.

## Manual checks

- Delete `%AppData%\AiMeter\settings.json`, start: wizard appears, no widget, tray icon present.
- Sign into Claude through the wizard: status turns green; Next enables.
- Customize: each layout card changes the real widget immediately (Compact, Taskbar,
  Deskband on 24H2).
- Rename bars: live values listed; renaming updates the widget label as you type.
- Finish: tray tip shows; restart the app: no wizard, choices kept.
- Close with X on step 1: no wizard on next start; widget shows the empty state.
- Upgrade: start with a 2.1.0 `settings.json`: no wizard.
- Settings → Run setup again: wizard opens with current choices selected.

## Open questions

None. Reviewed 2026-11-30: the step-2 provider-list question is settled by D11 — show
every provider as a card.

## Order

After `0007-settings-preview-save-cancel.md`. Independent of the tray flyout plan; if
the flyout lands first, its **Sign in** button should open this wizard's step 2 when
onboarding is not completed.
