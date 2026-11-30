# Autostart: stale path repair + tray remove/add toggle — plan

**Date:** 2026-11-30
**Status:** Implemented 2026-11-30 — commit `9d426e1`.
The registry, move-exe and two-installs manual checks below are not done; they remain for the user.
**Out of scope:** per-user vs all-users (HKLM) startup; Startup Apps Task-Manager deep links;
autostart for the portable zip's updater; changes to the installer's `[Tasks]` flow.

## Overview

Two related gaps:

1. **No quick remove/add.** The only toggle is the "Launch at Windows startup" checkbox in
   Settings → General (`SettingsWindow.xaml:200`). Removing or re-adding the widget's
   autostart means opening Settings every time.
2. **Moving the exe breaks the registration silently.** The autostart entry is the
   `AiMeter` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, written as
   the quoted exe path at the time it was enabled (`StartupManager.SetEnabled`, which uses
   `Environment.ProcessPath`). Nothing ever rewrites it, so after moving the exe:
   - Windows keeps launching the **old** path — either a dead entry (nothing starts) or,
     worse, the old copy the user meant to retire.
   - `StartupManager.IsEnabled` still returns `true` (it only checks that *some* value
     exists, `StartupManager.cs:16-23`), so the Settings checkbox shows "enabled" while the
     registration points elsewhere.

## Decisions

| # | Decision |
|---|----------|
| D1 | `IStartupManager` becomes path-aware. New `StartupRegistration` enum — `NotRegistered`, `CurrentExe`, `OtherPath` — replaces the boolean `IsEnabled`. The UI no longer conflates "some entry exists" with "this exe is registered". |
| D2 | A registration that points at another live exe (`OtherPath`) is never silently "fine" and never silently "off" — it shows an explicit **warning** with the registered path, so the user understands why untick/re-tick fixes it. Settings: a warning line under the checkbox plus a **Use this copy** button that calls `SetEnabled(true)`; tray: the item header gains "(another copy is registered)". |
| D3 | **Self-heal on startup** for the unambiguous case: `App.OnStartup` (after DI resolves, before the widget shows) checks the entry; if it points at a path that no longer exists on disk, rewrite it to the current exe. The user moved the exe — their "launch at startup" intent should survive the move. If the old path still exists (a second install), leave the registry alone and show the D2 warning; the user decides. |
| D4 | Single writer: `StartupManager.SetEnabled(true)` stays the only code that writes the value. Startup self-heal and the "Use this copy" button both call it; no separate `Repair()` API. |
| D5 | `IStartupManager.Changed` event (raised after every registry write and after self-heal) keeps the tray item, the Settings checkbox and the warning in sync — toggling in one place refreshes the other. |
| D6 | Tray context menu gains a checkable **"Launch at Windows startup"** item between "Settings" and "Check for updates…" (`App.xaml`). `IsCheckable` + `IsChecked` bound to `TrayViewModel.LaunchOnStartup`. |
| D7 | The checkbox/tray checkmark mean "an autostart entry exists" (`NotRegistered` → unchecked, anything else → checked) — reality is never hidden. Repointing to *this* exe is the warning's job, not the checkbox's. |

## Design

### `IStartupManager` — path-aware registration

```csharp
public enum StartupRegistration
{
    NotRegistered,  // no Run value
    CurrentExe,    // Run value points at this exe
    OtherPath,      // Run value exists but points at a different path
}

public interface IStartupManager
{
    StartupRegistration Registration { get; }
    string? RegisteredPath { get; }   // unquoted path from the value; null when absent
    void SetEnabled(bool enabled);    // enable writes the current exe path
    bool RepairIfDeadPath();         // self-heal: true if a missing-path entry was rewritten
    event EventHandler? Changed;     // raised after any write/self-heal
}
```

`StartupManager` (`Services/StartupManager.cs`) implements it; the Run key/value names stay
unchanged so existing installs keep working. Path comparison is
`StringComparison.OrdinalIgnoreCase`; the parser strips one pair of surrounding quotes and
takes the token before any arguments (`"C:\…\AiMeter.exe" /arg` style values won't break it).

Registry access stays untestable; the pure logic moves to an internal helper so it can be
unit-tested without touching `Registry.CurrentUser`:

```csharp
// Services/StartupRegistrationEvaluator.cs
internal static class StartupRegistrationEvaluator
{
    public static StartupRegistration Evaluate(string? runValue, string? currentExePath);
    public static string? ExtractPath(string? runValue); // unquote, drop args
}
```

### Self-heal — `App.OnStartup` (`App.xaml.cs:81`)

After `_host.StartAsync()` (line 88), before `WidgetHostManager.Initialize()`:

```csharp
try
{
    if (_host.Services.GetRequiredService<IStartupManager>().RepairIfDeadPath())
        _logger.LogInformation("Startup entry pointed at a missing path; rewrote it to the current exe.");
}
catch (Exception ex) { /* log, never block startup on registry access */ }
```

`RepairIfDeadPath()` logic: read `RegisteredPath`; if it is non-null, differs from
`Environment.ProcessPath`, and `!File.Exists(registeredPath)` → rewrite via the same
`SetValue` as `SetEnabled(true)`, raise `Changed`, return `true`. Otherwise no-op.

### Tray toggle — `TrayViewModel` (`ViewModels/TrayViewModel.cs`) + `App.xaml`

Inject `IStartupManager`; subscribe to `Changed` (post `OnPropertyChanged` via `IUiDispatcher`,
same pattern as `OnUpdateStateChanged`):

```csharp
/// <summary>True when any autostart entry exists (D7); the header (below) carries the warning.</summary>
public bool LaunchOnStartup
{
    get => _startupManager.Registration != StartupRegistration.NotRegistered;
    set => _startupManager.SetEnabled(value);
}

/// <summary>Menu text; grows a warning suffix when the entry points at another copy (D2).</summary>
public string LaunchOnStartupHeader => _startupManager.Registration == StartupRegistration.OtherPath
    ? "Launch at Windows startup (another copy is registered)"
    : "Launch at Windows startup";
```

`App.xaml` context menu, between "Settings" and "Check for updates…":

```xml
<MenuItem Header="{Binding LaunchOnStartupHeader}"
          IsCheckable="True"
          IsChecked="{Binding LaunchOnStartup}" />
```

The `Changed` handler raises `OnPropertyChanged` for both properties, so the header flips
back to the plain text as soon as the entry is repointed or removed.

### Settings — checkbox + warning (`SettingsViewModel.cs:87-95`, `SettingsWindow.xaml:200`)

`LaunchOnStartup` keeps "entry exists" semantics (D7): `get` returns
`Registration != NotRegistered`, the setter calls `SetEnabled` and no longer raises
`PropertyChanged` itself — in the VM constructor, subscribe to `IStartupManager.Changed` and
raise `OnPropertyChanged` for `LaunchOnStartup`, `IsStartupOtherCopy`,
`StartupRegisteredPath` and `StartupWarningText`.

New warning members on `SettingsViewModel`:

```csharp
/// <summary>True when the Run value points at a different exe than the running one (D2).</summary>
public bool IsStartupOtherCopy => _startupManager.Registration == StartupRegistration.OtherPath;

/// <summary>Path currently registered, shown in the warning; null when not applicable.</summary>
public string? StartupRegisteredPath => IsStartupOtherCopy ? _startupManager.RegisteredPath : null;

/// <summary>Formatted warning line shown under the checkbox.</summary>
public string? StartupWarningText => IsStartupOtherCopy
    ? $"Startup is registered to another copy: {_startupManager.RegisteredPath}"
    : null;

[RelayCommand]
private void UseThisCopy() => _startupManager.SetEnabled(true);   // repoints the entry (D4)
```

Under the existing checkbox in `SettingsWindow.xaml`, a warning `TextBlock` + button
(collapses when `IsStartupOtherCopy` is false):

```xml
<CheckBox Content="Launch at Windows startup" IsChecked="{Binding LaunchOnStartup}" Margin="0,0,0,8" />
<StackPanel Visibility="{Binding IsStartupOtherCopy, Converter={StaticResource BooleanToVisibilityConverter}}">
    <TextBlock Text="{Binding StartupWarningText}" TextWrapping="Wrap" Foreground="{DynamicResource WarningBrush}" />
    <Button Content="Use this copy" Command="{Binding UseThisCopyCommand}" HorizontalAlignment="Left" />
</StackPanel>
```

No system `MessageBox` for the warning — it renders light-themed (same rule as plan 0007
D6); the inline `TextBlock` follows the current Settings theming. Check the tab for an
existing warning/negative color resource first and reuse it instead of adding
`WarningBrush` as a new brush.

Edge case, accepted: the user runs a second copy while the entry points at a still-existing
first copy — the checkbox stays checked (an entry *does* exist), the warning explains where
it points, and "Use this copy" repoints it to the running exe. That is the least surprising
reading of "launch *this* at startup" once the mismatch is visible.

## Workstreams

| # | Step | Files | Effort (h) | Risk |
|---|------|-------|-----------|------|
| 1 | `StartupRegistration` enum, `StartupRegistrationEvaluator`, interface + `StartupManager` rewrite (`Registration`, `RegisteredPath`, `Changed`, `RepairIfDeadPath`) | `Services/IStartupManager.cs`, `Services/StartupManager.cs`, new `Services/StartupRegistrationEvaluator.cs` | 1.5 | low — isolated registry code, single consumer pair |
| 2 | Self-heal call in `App.OnStartup` with try/catch + log | `App.xaml.cs` | 0.5 | low |
| 3 | Tray toggle: `TrayViewModel` properties + `Changed` subscription, `App.xaml` menu item with dynamic header | `ViewModels/TrayViewModel.cs`, `App.xaml` | 1 | low |
| 4 | Settings: checkbox semantics swap + `Changed` subscription + inline warning ("another copy" text, `UseThisCopyCommand` button, warning brush reuse) | `ViewModels/SettingsViewModel.cs`, `Views/SettingsWindow.xaml` | 1 | low |
| 5 | Tests: evaluator table-driven cases (null, quoted/unquoted, case-insensitive, args suffix, other path); `FakeStartupManager` extended to the new interface + `Changed`; fix any existing VM tests asserting `IsEnabled` | `tests/AiMeter.Tests/…` | 1.5 | low |

## Verify

1. `dotnet build` and `dotnet test` pass.
2. Run the app → tray right-click → toggle "Launch at Windows startup" on and off;
   `regedit` shows the `AiMeter` value appearing (quoted, current exe) and disappearing.
   Settings checkbox follows without reopening the window, and vice versa.
3. Move-exe scenario: enable autostart, move the built exe to another folder, delete the
   old copy, launch from the new location → registry value now points at the new path
   (self-heal), tray and Settings show checked.
4. Two-installs scenario: leave an old copy in place, launch the new one → Settings shows
   the checkbox **checked** with the "registered to another copy" warning naming the old
   path; the tray item reads "(another copy is registered)"; the registry stays untouched
   until **Use this copy** (or tray untick/re-tick), after which the value points at the new
   exe and both surfaces revert to the plain, warning-free state.

## Coordination with other plans

- **0009 (tray flyout):** both plans add items to the `App.xaml` tray context menu and
  members to `TrayViewModel` — this plan's checkable item between "Settings" and "Check
  for updates…", 0009's "Hide Widget" next to "Show Widget". No conflict; land this plan
  first (smaller, low-risk) rather than editing `App.xaml` in parallel branches.