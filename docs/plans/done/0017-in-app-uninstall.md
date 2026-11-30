# In-app "Uninstall AiMeter" button — plan

**Date:** 2026-11-30
**Baseline:** `6c1c446`
**Status:** Implemented 2026-11-30 — steps: `84bb96d`, `1204a85`, `b16a047`, `e3985b9`,
`56c5f71`, `83ef419`; review fixes: `919c6ec`, `96505b4`, `3765315`, `59655c4`, `d8521dc`.
Both `.iss` scripts compile with Inno Setup 6.5.1 (`iscc` proof, 2026-11-30), so
`UninstallSilent()` builds; the 6.3 floor is stated in the headers, not tested against a
6.3.x compiler. Manually verified 2026-11-30, portable/dev-copy path: the in-app uninstall
deleted only `AiMeter.exe` (the `bin` directory and neighbours survived), removed
`%AppData%\AiMeter` and the Run value, left no failure log and self-cleaned its batch.
Still open: the installer-path checks (installed copy, both installers, interactive
Add/Remove-Programs prompt, stale-installer copy) and the Cancel / crash-after-step-1 /
failed-wipe checks — the two setup exes for them sit in `installer\Output`. Nothing was
packaged, published or deployed.

**Goal:** a danger-zone section at the bottom of the settings sheet with one button,
**Uninstall AiMeter**, that removes everything the app leaves on the machine: logins,
logs, autostart, user data, program files and the Add/Remove-Programs entry.

**Out of scope:** uninstalling for other Windows users (the app is per-user);
removing the .NET 10 Desktop Runtime or WebView2 Runtime (shared, not ours);
new installer-side behaviour beyond one gating edit — the `.iss`
"also remove user data?" prompt is wrapped in `if not UninstallSilent()` so it
still appears for interactive Add/Remove-Programs uninstalls but is skipped for
the in-app silent run (ruled: keep the question for interactive uninstalls).

## Revision log

| Rev | Date | Change |
|---|---|---|
| 0 | 2026-11-30 | Initial plan. |
| 1 | 2026-11-30 | Review fixes: `.iss` prompt gated on `UninstallSilent` instead of relying on `/SUPPRESSMSGBOXES` (which does not suppress script MsgBox); both live uninstallers run when both AppIds are installed (shared install dir); batch kills the WebView2 children and retries the data wipe, and on persistent failure writes `%LOCALAPPDATA%\AiMeter-uninstall.log` and shows a report dialog; failure surface defined in the danger section (none existed in the VM); Manual-mode wording split into portable vs stale-installer cases; steps/tests cover the hardcoded eleven-section navigation test and the "eleven sections" docs wording; launcher seam wording pinned (`UseShellExecute=false`, `CreateNoWindow`, `Wait-Process` treats "no such process" as success). |
| 2 | 2026-11-30 | Implemented. Review round 1 fixes: the confirm dialog sets `DialogResult` (without it `ShowDialog()` returns null and nothing ever starts); the leftover line is shown for `Installer` + stale as well as `Manual`, and worded as staying behind rather than being removed; a `Manual` plan with no exe path stops with a status hint before the dialog; a failed start restores the Run value it removed; the wipe retry delays with `ping` (`timeout` collapses under `CreateNoWindow`); the scroll spy reaches the short last section; the danger corpus quotes the sheet hint too. Review round 2 fixes: the extra uninstaller poll was dropped — Inno's first phase exits only after the second phase's `WM_KillFirstPhase`, so `start /wait` already serializes the AppIds. Both `.iss` headers now state Inno Setup 6.3+, which `UninstallSilent()` needs. |
| 3 | 2026-11-30 | `iscc` proof: both `.iss` compile with Inno Setup 6.5.1 — installed on the machine all along (not on `PATH`, so the earlier "no Inno Setup" claim was wrong). Manual verification of the portable/dev-copy path: exe-only deletion with the containing directory intact, `%AppData%\AiMeter` and the Run value gone, no failure log, no leftover batch. |

## Where things stand

The app's full on-disk footprint (all per-user, no admin):

| What | Where | Owned by |
|---|---|---|
| Exe / program files | `%LocalAppData%\Programs\AiMeter\` (installed) or arbitrary (dev/portable, incl. update-replaced exes) | Inno uninstaller knows the installed case via `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\{AppId}_is1` → `UninstallString`; two AppIds, both installing into the same `{app}` dir: `{8F3B7B7B-…}` (framework build, `aimeter.iss`) and `{A1C2D3E4-…}` (full/single-exe build, `aimeter-full.iss`); a user may have run both setups, leaving two ARP entries and two `unins*.exe` |
| Logins | `%AppData%\AiMeter\WebView2\` (Claude/OpenCode cookies) + `mistral.key` (DPAPI) | `MistralCredentialStore`, WebView2 user-data folder per `ClaudeApiClient`/`OpenCodeApiClient` |
| Logs | `%AppData%\AiMeter\logs\aimeter-{date}.log` | `FileLogger` (all providers share the folder) |
| Settings / cache / update state | `%AppData%\AiMeter\settings.json`, `cache.json`, `update-state.json` | `SettingsManager`, `FileMetricCacheStore`, `FileUpdateStateStore` |
| Autostart | HKCU `…\CurrentVersion\Run` value `AiMeter` | `StartupManager.SetEnabled(false)` already removes it |
| Shortcuts + ARP entry | Start Menu, desktop, `UninstallRegistryKey` | Only Inno `unins*.exe` removes these cleanly |

Relevant existing mechanics:

- A **running exe cannot delete itself**, but it *can* be moved aside —
  `UpdateInstaller.MoveTargetAside` relies on this. The uninstall flow must
  therefore perform deletions **after** the process exits.
- `Services/Updates/IProcessLauncher.cs` already abstracts `Process.Start` for
  tests; the cleanup-helper launch uses it. Its only seam is
  `Start(ProcessStartInfo)` — "detached" means `UseShellExecute = false` with
  `CreateNoWindow = true`; child processes outlive the parent on Windows, which
  is what the helper needs.
- `SettingsWindow` is the master-detail sheet from plan 0016: eleven sections
  (`appearance … diagnostics`) as `Tag`-keyed `StackPanel`s in one scroll viewer;
  rows use the `SettingRow` border style; the search corpus is a hardcoded
  `SearchText` per `SectionInfo` in `SettingsViewModel` (plans `cf255de`/`1b5da0f`
  tightened this — the new section must be added to the corpus too, and the
  `SettingsSectionNavigationTests` test that hardcodes the eleven ids must be
  updated to twelve).
- `SettingsViewModel` (DI-resolved services, `RelayCommand` pattern, e.g.
  `RunSetupAgainCommand`, `OpenLogsFolderCommand`); edit-session semantics
  (`BeginEditSession` / Save / Cancel) exist but an uninstall discards the
  session — nothing is saved on the way out. The VM has **no existing error/status
  surface**; the danger section gets its own status hint row for pre-exit
  failures.
- `App.xaml.cs`: `ShutdownMode.OnExplicitShutdown`, singletons via
  `Microsoft.Extensions.DependencyInjection`; `SettingsViewModel` is resolved and
  already receives `IStartupManager`.
- Tests: `tests/AiMeter.Tests` — xUnit, VM-level tests bind the VM not the XAML
  (`SettingsViewModelTests`, `SettingsSectionNavigationTests`, `Fakes/` — a
  `FakeProcessLauncher` and `FakeStartupManager` already exist).

## Decisions

| # | Decision |
|---|---|
| D1 | **Full data wipe.** The uninstall deletes the entire `%AppData%\AiMeter` folder — logins (WebView2 profile + `mistral.key`), logs, `settings.json`, `cache.json`, `update-state.json`. Matches the "leave nothing behind" intent; a reinstall starts from defaults. |
| D2 | **Every live uninstaller runs.** `BuildPlan()` probes both `_is1` keys and collects every `UninstallString` whose quoted path passes `File.Exists`. The batch runs each collected `unins*.exe` sequentially (`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`) — each removes only what it installed, so the framework and full/single-exe installs each lose their own program files and ARP entry; order does not matter. `/SUPPRESSMSGBOXES` does **not** suppress script-created MsgBox calls, so the `.iss` "also remove user data?" prompt is gated on `UninstallSilent()` (interactive Add/Remove-Programs uninstalls keep the question; the in-app silent run skips it). The app wipes `%AppData%\AiMeter` itself either way. **Mechanism = Installer** when at least one live uninstaller exists, otherwise **Manual**. |
| D3 | **Manual fallback, two distinct cases.** With no live uninstaller: (a) *portable/dev copy* — delete only `AiMeter.exe` (plus `.old`-style updater leftovers), never the containing directory, which in dev trees is `bin\…` inside the repo; shortcuts/ARP don't exist to begin with; (b) *stale installed copy* (a `_is1` key exists but its `unins*.exe` is gone) — same deletion scope, but shortcuts, the ARP entry and program files besides the exe are known leftovers; the confirm dialog says so explicitly in this case, driven by `BuildPlan()`. Note an updater-replaced *installed* copy is not Manual: the updater moves the exe aside, `unins*.exe` and the registry key survive. |
| D4 | **All deletion happens after exit.** The app only (a) removes the Run value, (b) writes a cleanup batch to `%TEMP%`, (c) starts it detached, (d) exits. The batch waits for our PID to exit (`Wait-Process -Id <pid>`; a "no such process" error means the app is already gone and counts as success), kills any `msedgewebview2.exe` children whose command line references our user-data folder, then retries the `%AppData%\AiMeter` wipe until clean or the attempt budget runs out, then runs the uninstaller(s) or deletes the exe, then deletes itself. Nothing destructive runs while the app still holds files open. |
| D5 | **Failure is reported, not swallowed.** If the data wipe still fails after the retries, the batch writes `%LOCALAPPDATA%\AiMeter-uninstall.log` (outside the folder being deleted) with what it attempted and what survived, and shows a Windows message box naming the leftover path and the log location. Nothing is left running to report in-app, so the log + dialog is the report. |
| D6 | **Danger-zone section.** A twelfth section `danger`, rendered last, visually separated (red accent border/title), with one row: label "Uninstall AiMeter", hint "Removes logins, logs, settings and the program itself. This cannot be undone.", a destructive-styled button, and a status hint row (initially collapsed) for pre-exit failures reported by `Uninstall()`. It joins the search corpus like every other section. |
| D7 | **Two-step confirm.** Button opens a modal confirm dialog listing exactly what will be removed (the table above, in user wording) with **Cancel** (default) and **Uninstall**. No typed-phrase gate; the dialog is explicit enough and the action is local-only. |

## Design

### New service: `Services/UninstallService.cs` (+ `IUninstallService.cs`)

```
IUninstallService
  UninstallPlan BuildPlan()      // what exists + which mechanism will run
  UninstallResult Uninstall()   // prepare + launch helper; app must exit right after
```

- `BuildPlan()` probes, without deleting anything:
  HKCU `…\Uninstall\{8F3B7B7B-3B4B-4B9B-9B7B-1A2B3C4D5E6F}_is1` and
  `…\{A1C2D3E4-F5A6-4B7C-8D9E-0F1A2B3C4D5E}_is1` for `UninstallString`; extracts each
  quoted path and requires `File.Exists` → live uninstallers; plan carries the list.
  Non-empty list → mechanism `Installer`; otherwise `Manual` with
  `Environment.ProcessPath` as the exe to delete.
- `Uninstall()` runs, in order:
  1. `IStartupManager.SetEnabled(false)` — removes the Run value *before* exit so
     a crash mid-way can't resurrect autostart.
  2. Writes `%TEMP%\aimeter-uninstall.cmd` (generated fresh each run). The batch:
     - `powershell -NoProfile -Command "Wait-Process -Id <pid>"` — an error here
       ("cannot find a process") means the app is already gone and counts as
       success, not a failure to retry;
     - kills leftover `msedgewebview2.exe` children whose command line references
       `%AppData%\AiMeter\WebView2` (they may outlive the parent briefly and
       hold handles on the login cookies);
     - `rd /s /q "%APPDATA%\AiMeter"` in a bounded retry loop (`if exist` +
       `timeout` between attempts) so a slow WebView2 teardown doesn't leave a
       half-deleted folder;
     - on persistent failure: writes `%LOCALAPPDATA%\AiMeter-uninstall.log` and
       shows a report dialog naming the leftover folder and the log path (D5);
     - `Installer` case: runs each live uninstaller in turn,
       `"<unins path>" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`;
       `Manual` case: `del /f /q "<exe>"` plus any `<exe>.old`-style leftovers the
       updater moved aside;
     - `del /f /q "%TEMP%\aimeter-uninstall.cmd"` (self-cleanup, last line).
     Path quoting rules follow `StartupManager`/installer conventions (quote
     everything; `%APPDATA%` expansion inside the batch, not pre-expanded by the
     app, so it stays per-user even under elevation differences).
  3. Starts the batch via `IProcessLauncher` (`cmd.exe /c`, `UseShellExecute =
     false`, `CreateNoWindow = true`) and returns; **the caller must exit
     immediately** (documented on the interface and asserted by the VM).
- The service takes `IStartupManager` and `IProcessLauncher` via constructor; pure
  registry/file probes go through small injectable delegates (`Func<…>` defaults,
  same pattern as `UpdateInstaller`'s test seams) so tests can fake HKCU and the
  launcher.

### `SettingsViewModel`

- New injected `IUninstallService`; new `UninstallCommand` (relay, no busy-flag
  needed — the app exits on success).
- Command flow: show confirm dialog (D7) → on confirm, call `Uninstall()` →
  `Application.Current.Shutdown()` (`OnExplicitShutdown` mode makes this the
  single exit path; the batch's `Wait-Process` handles the rest). A returned
  pre-exit failure (e.g. the batch couldn't be written) sets the danger
  section's status hint row — the VM has no other error surface — and never
  exits.
- `BuildPlan()` drives the dialog text so the list never lies: rows that don't
  apply are worded accordingly (no ARP entry in the portable case; leftover
  shortcuts/ARP/program files in the stale-installer case; both installers
  listed when both are live).

### XAML (`Views/SettingsWindow.xaml`)

- Twelfth `StackPanel Tag="danger"` after `diagnostics`, same sheet grammar:
  red-tinted `SheetSectionTitle` variant ("UNINSTALL", hint "removes everything"),
  one `SettingRow` with label + hint + a `DangerButton` style (keyed style in
  `SettingsStyles.xaml`, red background — keyed, not implicit, per the 0016
  shared-styles constraint), plus a collapsed status hint row for pre-exit
  failures.
- Confirm dialog: small themed `Window` (same pattern as `MistralKeyWindow`),
  Cancel default button, Esc = cancel.

### Installer scripts (both `aimeter.iss` and `aimeter-full.iss`)

- One behaviour edit each: wrap the `CurUninstallStepChanged` user-data MsgBox in
  `if not UninstallSilent()` (Inno Setup 6.3+) so interactive Add/Remove-Programs
  uninstalls keep the question and the in-app silent run skips it (D2).
- Header comments in both gain a note that the in-app uninstall is the preferred
  route (comment only).

### Docs

- `docs/privacy.md`: "Deleting your data" gains the in-app uninstall as the
  primary removal route (the `%AppData%` manual instruction stays as fallback).
- `README.md` (Settings section) + `docs/design.md` (Settings window section):
  these say "eleven sections" and enumerate them — update the count to twelve
  and add Uninstall/Danger to the enumeration.
- No other doc lists the sections.

## Steps

1. `IUninstallService` + `UninstallService` (probe both keys, batch generation
   with kill/retry/report logic, launch), DI registration in `App.xaml.cs`.
2. `.iss` gating edit (`UninstallSilent`) + header notes in both scripts.
3. Danger button style + status hint row + confirm dialog window (XAML/code-behind
   only).
4. `SettingsViewModel`: injection, `UninstallCommand`, plan-driven dialog text.
5. Settings XAML: `danger` section + corpus entry; update
   `SettingsSectionNavigationTests`'s hardcoded eleven-section list to twelve.
6. Docs (`privacy.md`, `README.md`, `design.md`).

## Tests (`tests/AiMeter.Tests`)

- `UninstallServiceTests`: batch content per mechanism (installer vs manual),
  both live uninstallers appear when both keys probe live, Run-value removal is
  called first, launcher receives a `cmd.exe` start with `UseShellExecute=false` /
  `CreateNoWindow=true`, probe falls back to `Manual` when the uninstaller path
  is missing/stale, the batch retries the wipe and writes the failure log when
  the folder survives (assert on generated batch text).
- `SettingsViewModelTests` addition: `UninstallCommand` calls the service and
  requests shutdown only after a confirmed dialog; Cancel leaves everything
  untouched; a service failure sets the status hint and does not exit (fake
  service records calls).
- `SettingsSectionNavigationTests` addition: `danger` is last, reachable via
  search (e.g. "uninstall"), and the corpus matches visible text.

## Manual checks

- Installed copy (each installer alone): uninstall from settings → after exit,
  `%AppData%\AiMeter` gone, `Run` value gone, Start-Menu/desktop shortcuts gone,
  ARP entry gone, `%LocalAppData%\Programs\AiMeter` gone; the user-data prompt
  must **not** appear (silent run).
- Both installers installed: both ARP entries gone after the in-app uninstall.
- Interactive ARP uninstall (after the `.iss` edit): the user-data question
  still appears and still works both ways.
- Portable/dev copy: only the exe is deleted; the `bin` directory and neighbours
  survive; dialog listed no shortcuts/ARP rows.
- Stale installed copy (registry key present, `unins*.exe` deleted): exe deleted,
  dialog warned about leftover shortcuts/ARP/program files.
- Cancel path: nothing deleted, app keeps running, settings session intact.
- Autostart-off crash-safety: kill the app after step 1 (before exit) → Run
  value already gone, everything else untouched.
- Failed-wipe report: keep a handle on a file under `%AppData%\AiMeter` in
  another process that survives the retry window → report dialog appears,
  `%LOCALAPPDATA%\AiMeter-uninstall.log` written.
