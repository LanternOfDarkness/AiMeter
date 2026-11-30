# Settings: live preview for every setting, with Save and Cancel — plan

**Date:** 2026-11-20
**Status:** Implemented 2026-11-30 — commits `a6168ab`, `6f66679`.
The manual checks below are not done; they remain for the user.
**Out of scope:** "Reset to defaults"; undo history; account login/logout (stays immediate,
see D4).

## Overview

Every change in Settings shows on the widget immediately, but nothing is written to disk until
**Save**. **Cancel** (or closing the window and choosing *Discard*) puts every setting back to
how it was when the window opened.

## Where things stand

The window mixes three behaviours today, and one of them leaks:

| Setting | Today |
|---|---|
| Opacity, background, padding, font size, numeric values, Compact tuning, layout mode, colour mode, show over fullscreen, alerts, auto update check | Bound straight to `Config` → applies live, written on **Save & Close** |
| Metric visibility, custom labels, custom colours | Edited on `MetricOption` copies → applied only on **Save & Close** (`SettingsViewModel.Save`) |
| Launch at Windows startup | Written to the registry immediately (`LaunchOnStartup` setter) |
| Account login/logout | Immediate |

The leak: closing with the X button only hides the window (`SettingsWindow.OnClosing`). The
live `Config` changes stay in memory and get written by the **next unrelated
`ISettingsManager.Save()`**, e.g. `WidgetViewModel.PersistPosition` after a widget drag, or
`ToggleLayout` from the widget menu. So there is no real cancel, and abandoned edits can
silently become permanent. Metric edits, by contrast, are discarded on reopen by
`ResyncMetricSelections()`.

## Decisions

| # | Decision |
|---|----------|
| D1 | One model for all settings: **preview live, persist on Save, revert on Cancel.** |
| D2 | Metric visibility/labels/colours become live too (the widget updates as you type or tick). |
| D3 | Launch at startup becomes a draft value applied to the registry on Save. It has no visible preview, but it follows the same Save/Cancel rule. |
| D4 | Account login/logout stays immediate and is not reverted by Cancel. Signing in is an action, not a preference; it is labelled as such in the UI (hint text "Takes effect immediately"). |
| D5 | Footer: **Cancel** (secondary) and **Save** (primary). Both close the window. Save is disabled while there are no changes. An "Unsaved changes" hint with a dot shows on the left while dirty. |
| D6 | X button or Esc with unsaved changes shows an in-window confirm bar: **Save**, **Discard**, **Keep editing**. Without changes it just closes. No system `MessageBox` (it renders light-themed). |
| D7 | While an edit is open, any other `Save()` caller (widget drag, layout toggle) writes the **committed** settings plus the current runtime state, never the preview values. |

## Design

### Settings vs runtime state

`AppConfig` holds two kinds of data. Mark the runtime kind with a new attribute so the edit
session can tell them apart without a hand-kept list:

```csharp
[AttributeUsage(AttributeTargets.Property)]
public sealed class RuntimeStateAttribute : Attribute { }
```

Applied (via `[property: RuntimeState]` on the `[ObservableProperty]` fields) to:
`WidgetLeft`, `WidgetTop`, `TaskbarDockTop`, `HasClaudeSession`, `HasOpenCodeSession`,
`SeenMetrics`. Everything else that is serialized is a user setting. The onboarding plan's
`OnboardingCompleted` flag is also runtime state.

### Edit session — `Managers/SettingsManager.cs`

```csharp
public interface ISettingsManager
{
    AppConfig Current { get; }
    bool IsEditing { get; }
    void Load();
    void Save();
    void BeginEdit();     // snapshot user settings; no-op if already editing
    void CommitEdit();    // write Current, drop snapshot
    void CancelEdit();    // restore user settings from snapshot, drop snapshot
    bool HasPendingChanges { get; }
    event EventHandler? PendingChangesChanged;
}
```

- **Snapshot** = a deep copy of `Current` via a JSON round-trip (lists and dictionaries must
  not be shared references).
- **Restore** copies every writable, non-`[RuntimeState]` property from the snapshot onto
  `Current`, reusing the reflection loop that `Load()` already has (extract it into a
  `CopySettings(from, to, includeRuntime)` helper). Each assignment raises `PropertyChanged`,
  so the widget, `WidgetHostManager` and `UpdateManager` react exactly as they do to a live
  edit.
- **`Save()` while editing** serializes a merge: snapshot user settings + `Current` runtime
  state. Outside an edit it behaves as today.
- **Dirty check**: serialize the user-settings projection of `Current` and compare with the
  snapshot's. Recompute on `Current.PropertyChanged` (cheap: one small JSON document) and
  raise `PendingChangesChanged` only when the boolean flips.
- **Newly discovered metrics during an edit**: `ProviderManager` adds first-seen metrics to
  both `SeenMetrics` (runtime) and `SelectedMetrics` (setting). A plain restore would drop the
  auto-selection while `SeenMetrics` remembers the name, hiding that metric forever. Rule: on
  `CancelEdit`, any name in `Current.SeenMetrics` that is not in the snapshot's `SeenMetrics`
  keeps its current `SelectedMetrics` membership.
- Add a constructor overload `SettingsManager(string settingsFilePath, ILogger?)` so tests can
  use a temp file; the parameterless path stays `%AppData%\AiMeter\settings.json`.

### Settings view model

- `SettingsWindow.ShowOrActivate()` → `BeginEdit()` then rebuild `MetricOptions` from
  `Config` (replaces `ResyncMetricSelections`, whose job the session now does).
- `MetricOption` changes write through to `Config` immediately: subscribe to each option's
  `PropertyChanged`, then assign **new** `SelectedMetrics` / `MetricLabels` /
  `MetricColors` instances (so `PropertyChanged` fires) and call
  `IProviderManager.RefilterMetrics()`. Move the mapping that `Save` does today into
  `ApplyMetricOptionsToConfig()`. `RefilterMetrics` has no network call, so per-keystroke is
  fine; a label that is only whitespace maps to "no override", as today.
- `ProviderManager.RefilterMetrics` also has to run after `CancelEdit` restores the three
  metric settings: subscribe to those property names in the manager, or call it from
  `SettingsViewModel.Cancel`. Prefer the manager subscription so any future caller is covered.
- `LaunchOnStartup` reads/writes a draft field initialised from `IStartupManager.IsEnabled`
  in `ShowOrActivate`; `Save` applies it. Include it in `HasChanges`.
- Commands: `SaveCommand` (`CommitEdit`, apply launch-at-startup, hide), `CancelCommand`
  (`CancelEdit`, hide), `RequestCloseCommand` (X/Esc: close if clean, otherwise show the
  confirm bar). `HasChanges` = `HasPendingChanges || launchDraftChanged`.

### Window

- Footer replaces the single **Save & Close** button:
  `[● Unsaved changes]                     [Cancel] [Save]`.
- Confirm bar: a strip that slides over the footer —
  "You have unsaved changes. [Keep editing] [Discard] [Save]".
- `OnClosing` routes through `RequestCloseCommand` instead of hiding unconditionally.
- Accounts card gets the hint "Sign-in changes take effect immediately."
- Esc = `RequestCloseCommand`; Ctrl+S = `SaveCommand`.

### Layout mode while previewing

Switching to Deskband and back is async (`WidgetHostManager.ApplyMode` awaits the library),
and `ApplyMode` currently returns early while `_switching` is true. A Cancel during a switch
would then be ignored and leave the wrong host up. Change `ApplyMode` to loop: after a switch
finishes, re-read `EffectiveMode()` and switch again if it no longer matches.

### Other writers during an edit

- `WidgetViewModel.PersistPosition` → fine via D7 (position is runtime state).
- `WidgetViewModel.ToggleLayout` while Settings is open changes `Current.WidgetLayoutMode`;
  the Settings window shows it as a pending change and Cancel reverts it. Its `Save()` call
  writes committed values only (D7). Acceptable and consistent.
- Tray **Exit** with Settings open: nothing is written; the preview is lost. Acceptable.

## Steps

1. `RuntimeStateAttribute`, apply to the six properties; `CopySettings` helper extracted from
   `Load()`.
2. Edit session in `SettingsManager` + interface; path constructor; tests.
3. `ProviderManager` re-filters on metric-setting `PropertyChanged`.
4. `WidgetHostManager.ApplyMode` converges after concurrent changes.
5. `SettingsViewModel`: live metric options, launch draft, Save/Cancel/RequestClose, dirty
   state. Remove `ResyncMetricSelections` and update its tests.
6. `SettingsWindow.xaml(.cs)`: footer, confirm bar, closing route, key bindings.
7. Docs: README settings section, `docs/design.md`, `CHANGELOG.md`.

## Tests

- `SettingsEditSessionTests` (new, temp settings file):
  - edit → change opacity → Cancel → value restored, file unchanged;
  - edit → change → Commit → file has new value;
  - edit → change opacity → `Save()` (simulating a widget drag with a new `WidgetLeft`) → file
    has the old opacity and the new `WidgetLeft`;
  - list/dictionary settings are deep-copied (mutating `Current.MetricLabels` after
    `BeginEdit` does not change the snapshot);
  - metric first seen during the edit stays selected after Cancel;
  - `HasPendingChanges` flips true on change and back to false when the value is set back.
- `SettingsViewModelTests`: ticking a metric updates `Config.SelectedMetrics` and calls
  `RefilterMetrics`; launch-at-startup is applied only on Save; RequestClose with no changes
  closes, with changes shows the confirm bar.
- `ProviderManagerRefilterTests`: restoring `MetricLabels` triggers a refilter.

## Manual checks

- Drag every slider: widget changes live. Cancel: widget returns to the old look.
- Rename a bar: widget label changes per keystroke. Cancel: old label back.
- Switch to Deskband, then Cancel quickly: floating widget comes back, no stray deskband.
- Change something, close with X → confirm bar; Discard reverts, Save persists, Keep editing
  stays.
- Change opacity, drag the widget, close with Discard, restart the app: opacity is the old
  value, position is the new one.
- Toggle launch at startup, Cancel: registry `Run` entry unchanged.

## Order

Do this before the onboarding plan: onboarding's Customize and Rename steps reuse
`BeginEdit`/`CommitEdit`/`CancelEdit` and the live metric-option wiring.
