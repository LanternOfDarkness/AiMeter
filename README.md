# AiMeter

A small Windows tray app that keeps your AI usage limits in view. An always-on-top widget
shows how much quota you have left and when it resets, for **Claude** (session, weekly and
Extra Usage limits), **OpenCode** (Go rolling, weekly and monthly usage) and **Mistral**
(Included API and Vibe Code monthly allowances).

**Website:** [lanternofdarkness.github.io/AiMeter](https://lanternofdarkness.github.io/AiMeter/)

| Compact | Taskbar |
|---------|---------|
| ![Widget – Compact layout](docs/compact-mode.png) | ![Widget – Taskbar layout](docs/taskbar-mode.png) |

**Deskband**: the bars embedded inside the Windows 11 taskbar.

![Widget – Deskband layout](docs/deskband-mode.png)

**Tray popup**: one left click on the tray icon shows every metric at once.

![Tray usage popup](docs/tray-popup.png)

## Download

**Latest release: v2.3.0**:
[AiMeter.exe](https://github.com/LanternOfDarkness/AiMeter/releases/download/v2.3.0/AiMeter.exe)
(31.6 MiB, win-x64)

```
SHA-256: f8a6852fb1b36dff5767863245d006a2a9f071d7fa04b5bb3e5cd43792bc3e35
```

It's a single portable `AiMeter.exe`: no installer, no zip. Put it in any folder you can
write to (so it can update itself) and run it. To check the download:
`Get-FileHash AiMeter.exe -Algorithm SHA256`.

**"Windows protected your PC"**: the exe isn't code-signed yet, so SmartScreen may warn the
first time you run a new version. Click **More info → Run anyway**.

Release notes for every version are in [CHANGELOG.md](CHANGELOG.md).

### Requirements

- Windows 11 24H2 (build 26100) or later, x64
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0); Windows offers
  to install it on first run if it's missing
- [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/), preinstalled on
  Windows 11

### First run

The first launch opens a four-step setup wizard:

1. **Start** — what AiMeter does, and the **Get started** button.
2. **Sign in** — log into Claude and/or OpenCode, or add a Mistral API key. Only the
   providers you use need a sign-in; **Skip for now** is available too.
3. **Choose bars** — tick the metrics you want, rename them and give them colours. The
   current remaining value is shown next to each bar while you rename it.
4. **Customize** — pick Compact, Taskbar or Deskband, choose a colour style, set the widget
   and background opacity, and decide whether AiMeter launches with Windows. The real
   widget previews each choice immediately.

**Finish** saves everything, hides the wizard and leaves AiMeter in the tray; a tray tip
points to the icon. Closing the window does the same, keeping the choices made so far.

Logins happen on the provider's own page inside an embedded browser; the session stays in
that browser's profile on your PC and AiMeter stores only a "logged in" marker. The Mistral
key is stored encrypted for your Windows user. You can reopen the wizard any time from
**Settings → Behavior → Run setup again**.

## What's new in v2.3.0

- **First-launch setup wizard.** A four-step Start → Sign in → Choose bars → Customize flow on
  the first run: sign into Claude, OpenCode or Mistral (skip what you don't use), tick and rename
  bars while their current values are shown, and preview the layout, colour style and opacity on
  the real widget before finishing. Reopen it any time from Settings → Behavior →
  **Run setup again**.
- **Tray usage popup and tray-only mode.** A single left click on the tray icon opens a compact
  popup with every selected metric — remaining values, reset times, stale markers, a refresh
  button and a gear that opens Settings. The popup footer can hide the widget entirely, leaving
  the popup as the only usage surface.
- **Settings redesigned.** The tabs are gone: a searchable index of twelve sections on the left,
  and one scrollable sheet of setting rows on the right, with live preview on the widget and an
  explicit **Save/Cancel**.
- **Widget fonts.** Settings → Text offers every installed font plus Ubuntu and Ubuntu Mono
  bundled with AiMeter; labels stay aligned and numerals stay tabular in any font.
- **Vertical bars.** On a taskbar docked to the left or right, Compact and Deskband render
  narrow vertical columns, and a new **Bar orientation** setting (Auto / Horizontal / Vertical)
  forces the fill axis in every layout.
- **Uninstall in the app.** Settings → Uninstall removes the logins, the Mistral key, logs,
  settings, cache and update state, the autostart entry, the shortcuts, the
  Add/Remove-Programs entry and the program itself — after a confirmation, with the app exiting
  first.
- Also fixed: hidden WebView2 windows and the Deskband no longer appear as ghost entries in
  Alt+Tab, closing Settings without saving no longer leaves preview values behind, and tray
  tooltips no longer render as empty boxes.

Full details: [CHANGELOG.md](CHANGELOG.md).

## Settings

Settings is one window: an index of twelve sections down the left — Appearance, Text, Layout,
Compact bars, Metrics shown, Behavior, Colors, Alerts, Updates, Accounts, Diagnostics and
Uninstall — with a search box above it, and a single scrollable sheet of settings on the
right. Click a section to jump to it or just scroll the sheet; the search box narrows the
index and the sheet to the sections that mention what you type. The footer under the sheet
holds the unsaved-changes dot, **Cancel** and **Save**. **Ctrl+S** saves; **Esc** closes the
window, or raises the confirm bar first when there are unsaved changes.

The bottom of the sheet has a danger zone whose **Uninstall AiMeter** button removes everything
AiMeter leaves on the machine: the Claude and OpenCode logins, the Mistral key, logs, settings,
cache and update state in `%AppData%\AiMeter`, the autostart entry, the Start-Menu and desktop
shortcuts, the Add/Remove-Programs entry and the program itself. It asks for confirmation
first, the app exits, and the rest happens after it is gone; it cannot be undone. A copy that
was never installed (a dev or portable exe) only loses the exe itself, and the confirmation
dialog says what actually applies.

Every change previews on the widget immediately. **Save** writes the settings to disk;
**Cancel**, or closing the window and choosing **Discard**, puts everything back to how it
was when Settings opened. Closing with unsaved changes asks first instead of silently
keeping them. Launch at Windows startup follows the same Save/Cancel rule. Account
sign-in is the exception: it takes effect immediately.

## Features

- **Claude, OpenCode and Mistral together.** Track them side by side; deselect any metric
  you don't want on the widget (Settings → Metrics).
- **Mistral monthly allowances.** Included API usage and Vibe Code usage, shown as
  `EUR used / limit` with their reset dates. Works with a standard API key; no Enterprise
  plan or Admin API key is needed.
- **Claude Extra Usage** as a dollar figure (`$used / $limit`) with a bar. On an "Unlimited"
  plan it shows the prepaid balance left instead.
- **Three layouts.**
  - **Compact**: a slim, draggable strip of bars with % left and a short reset label (`5h`,
    `2d 3h`). Bars per column, bar width, gaps, font family, size, labels and colors are
    adjustable. On a left or right taskbar the bars stand vertically.
  - **Taskbar**: thin vertical columns docked over the taskbar, each with a short code, the
    fill, % left and a countdown (`3.3h`, `5.2d`). Hover a column for details. A vertical
    taskbar switches to one horizontal row per metric.
  - **Deskband** (Windows 11 24H2+): the Compact bars inside the taskbar itself, kept clear of
    the Start button, app buttons and the notification area; on a vertical taskbar they become
    vertical columns. It recovers from Explorer restarts, DPI changes and monitor changes.
- **Bar orientation**: **Auto** (default) follows the taskbar's dock, while **Horizontal** or
  **Vertical** forces the fill axis in every layout. In Taskbar mode the docked window keeps
  the taskbar's shape, so an orientation forced against it can clip.
- **Aligned labels in any font**: labels line up in every layout, and tabular numerals keep
  percentages and countdowns from shifting as they change. Consolas is the default; Ubuntu and
  Ubuntu Mono are bundled with AiMeter, and any installed font can be picked in
  Settings → Text.
- **Bar colors**: fixed **Thresholds** (default), a smooth **Progressive** gradient, or
  **Pace** (quota left versus time to reset). Per-metric custom colors override all modes.
- **Offline-safe**: last known values stay on screen, marked stale, and survive restarts.
- **Notifications** when a quota runs low, runs out or resets.
- **Game friendly**: stays above borderless-fullscreen games and becomes click-through while a
  game on the same monitor has focus. Exclusive-fullscreen apps can't be overlaid.
- **Widget controls**: hover for Refresh / Settings / Switch Layout / Hide, or right-click
  anywhere on the widget.
- **Tray popup**: left-click the tray icon for a compact usage popup with every selected
  metric, a refresh button, a gear that opens Settings, and an update banner when a release is
  available. Right-click keeps the full menu.
- **Tray-only mode**: hide the floating widget and Deskband from the popup footer;
  **Show widget** restores whichever layout (Compact, Taskbar or Deskband) was selected.
- **Tray app** with launch at sign-in, adjustable opacity and hover dimming.
- **Self-update** from GitHub Releases, only after you approve it.

### Quota colors (Thresholds mode)

| Remaining | Color |
|-----------|-------|
| 75–100%   | Green |
| 50–75%    | Blue |
| 25–50%    | Orange |
| 10–25%    | Red |
| 0–10%     | Dark red |
| Unknown   | Gray |

In Taskbar mode, a thin **time bar** beside each column fills as the reset approaches: empty
right after a reset, full just before the next one.

## Updates

- About 15 seconds after launch, and then at most once a day, AiMeter checks GitHub for a
  newer stable release. Turn this off in Settings → Updates.
- **Nothing is downloaded until you approve it.** A new version shows up as a tray item and a
  balloon; the update window downloads only after you press **Download & install**. To check
  by hand, use the tray menu's **Check for updates…** or Settings → Updates →
  **Check now**.
- **Later** hides the notification for 24 hours. **Skip this version** keeps that release off
  the tray until you check by hand.
- The download must match the release's SHA-256 **and** its embedded version before it
  replaces the running exe. The old file is kept as `AiMeter.exe.old` until the new one starts,
  and a failed replace rolls back.
- If a new version doesn't start: delete `AiMeter.exe` and rename `AiMeter.exe.old` back to
  `AiMeter.exe`.
- Builds that can't replace themselves (debug builds, or a folder you can't write to) link to
  the release page instead.

## Your data

AiMeter has no server and no telemetry. It connects only to claude.ai, opencode.ai,
api.mistral.ai and, for update checks, GitHub. Everything it keeps is in `%AppData%\AiMeter`:

| File | Contents |
|------|----------|
| `settings.json` | Layout, colors, selected metrics, polling interval, notifications, position |
| `WebView2\` | The embedded browser profile that holds your Claude and OpenCode sessions |
| `mistral.key` | Your Mistral API key, DPAPI-encrypted for your Windows user |
| `cache.json` | Last successful usage numbers and reset times (no credentials) |
| `update-state.json` | Update checks, skipped versions, notification times |
| `logs\aimeter-{yyyy-MM-dd}.log` | Daily diagnostic log |

Log lines start with the app version and source revision, for example
`2026-11-19 05:34:26 [v2.1.0+1de1699] [Warning] …`, so a pasted line identifies its build.
Open the folder from Settings → Diagnostics → **Open logs folder**.

See the [privacy policy](https://lanternofdarkness.github.io/AiMeter/privacy/).

## Building from source

Building needs the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build src/AiMeter/AiMeter.csproj
dotnet run --project src/AiMeter/AiMeter.csproj
dotnet test
```

Release build (the single `AiMeter.exe` that ships):

```powershell
dotnet publish src/AiMeter/AiMeter.csproj -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -o publish/win-x64
```

Add `--self-contained true` for a ~65 MB exe that doesn't need the .NET runtime (WebView2 is
still required).

**Installer (optional, not published).** `installer/aimeter.iss` builds a per-user
[Inno Setup 6.3+](https://jrsoftware.org/isinfo.php) installer from the publish output
(`iscc installer/aimeter.iss`; `aimeter-full.iss` for the self-contained variant). It installs
to `%LocalAppData%\Programs\AiMeter` without an admin prompt, can add a startup entry and a
desktop shortcut, and installs the .NET and WebView2 runtimes if they're missing. Uninstalling
keeps `%AppData%\AiMeter` unless you choose to remove it.

Publishing a release: [docs/releasing.md](docs/releasing.md).

## Architecture

- **.NET 10 · WPF · MVVM** with `CommunityToolkit.Mvvm` and `Microsoft.Extensions.Hosting`
  dependency injection.
- Each provider implements `IProvider`. `ProviderManager` polls them, caches the last good
  data, filters by your selection and raises quota alerts.
- Providers fetch through a hidden WebView2 that reuses your logged-in session.
- The widget and settings share one live `AppConfig`, saved by `SettingsManager`.

Full design notes: [docs/design.md](docs/design.md).

## License

[MIT](LICENSE) © 2026 VeLab. AiMeter is an independent project, not affiliated with or
endorsed by Anthropic or OpenCode.
