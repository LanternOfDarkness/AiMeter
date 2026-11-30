# Widget font customization, with the Ubuntu fonts bundled — plan

**Date:** 2026-11-20
**Status:** Implemented 2026-11-30 — commits `ee430e3`, `b355e8e`, `971673e`.
The visual manual pass and the `docs/settings.png` refresh are not done; they remain for the user.
**Out of scope:** font weight/style settings; separate fonts per text role (label vs numbers);
changing the font of the Settings, Update and auth windows; the newer variable "Ubuntu Sans"
family.

## Overview

The user picks the font the widget uses, in Settings → **Text**, next to the existing
**Font size** slider. The list offers fonts that ship inside AiMeter (**Ubuntu** and
**Ubuntu Mono**, available even when they are not installed on the PC) followed by every font
installed on the system. The change shows on the widget in every layout (Compact, Taskbar,
Deskband) as soon as it is picked.

## Where things stand

- The widget font is hardcoded: `FontFamily="Consolas"` on the root of
  `Views/WidgetWindow.xaml` and `Views/DeskbandWidgetWindow.xaml`. All text below inherits it.
- Size is already configurable: `AppConfig.WidgetFontSize` (default 11), scaled per role by
  `FontScaleConverter`, with Taskbar mode clamping sizes to fit the docked column.
- Layout depends on font metrics in two places:
  - `WidgetViewModel.CompactRowHeight` = `ceil(size × 1.5) + 4`; the Compact and Deskband
    column wrap math relies on it.
  - `DeskbandWidgetWindow` re-measures its width when sizing settings change
    (`OnConfigChanged` → `ApplyContentSize`, plus the 2 s `MeasureContentWidth` timer).
- The README sells "The widget uses a monospaced font, so labels line up in every layout."
  In Compact mode the label column is aligned by `SharedSizeGroup="CompactLabelColumn"`, so a
  proportional font keeps the columns aligned. What it can break is numbers jittering in
  width as they change (`9%` → `10%`, `2d 3h` → `1d 23h`).
- No fonts are bundled today. `app.png`/`app.ico` are WPF `Resource` items, which survive
  single-file publish; fonts can ride the same way.

## Decisions

| # | Decision |
|---|----------|
| D1 | The default stays **Consolas**. Existing users see no change on upgrade, consistent with the other customization settings. |
| D2 | Bundle the classic **Ubuntu** family (Regular, Medium, Bold) and **Ubuntu Mono** (Regular, Bold) as static TTFs, embedded as WPF resources in `AiMeter.exe`. No system-wide install, no admin rights, no installer change. |
| D3 | The setting is stored as a string key: `"bundled:Ubuntu"`, `"bundled:Ubuntu Mono"`, or a system family name such as `"Consolas"`. The prefix means a bundled font always wins over an installed one of the same name, so every user sees the same glyphs. |
| D4 | If the stored system font is no longer installed, the widget falls back to Consolas and logs one warning. The stored value is **not** overwritten, so reinstalling the font brings it back. Settings shows the missing name as "(not installed)". |
| D5 | Turn on tabular numerals (`Typography.NumeralAlignment="Tabular"`) at the widget root so percentages and countdowns don't shift width with proportional fonts. Fonts without a `tnum` feature ignore it, which is harmless. |
| D6 | The picker scope is the widget only (all three layouts, including its tooltips and hover pill). The Settings window keeps the system UI font. |
| D7 | Picker: a `ComboBox` whose items render in their own face. Group "Included with AiMeter" (Ubuntu, Ubuntu Mono), then "Installed fonts" (`Fonts.SystemFontFamilies`, sorted by localized name, with symbol fonts such as Wingdings, Webdings, Marlett and Segoe MDL2/Fluent Icons removed). Typing jumps to a matching name (`IsTextSearchEnabled`). |

## Design

### Font files and licence

- Source: the static TTFs in Google Fonts' repository (`ufl/ubuntu/`, `ufl/ubuntumono/`),
  pinned to a commit. Record the commit hash and file
  SHA-256s in the commit message.
- Files go in `src/AiMeter/Fonts/`:
  `Ubuntu-Regular.ttf`, `Ubuntu-Medium.ttf`, `Ubuntu-Bold.ttf`,
  `UbuntuMono-Regular.ttf`, `UbuntuMono-Bold.ttf` (about 1.3 MB in total), plus
  `UFL.txt` (Ubuntu Font Licence 1.0, verbatim).
- `AiMeter.csproj`: `<Resource Include="Fonts\*.ttf" />`.
- Licence: UFL 1.0 allows bundling with software, including commercial and MIT-licensed
  software, as long as the licence travels with the fonts and modified fonts don't use the
  "Ubuntu" name. We don't modify them. Add a `THIRD-PARTY-NOTICES.md` at the repo root
  listing the fonts, their copyright (Canonical Ltd.) and the licence. Copy it and `UFL.txt`
  next to the exe in `publish`, so the installer's existing `{#MyPublishDir}\*` line ships
  them without edits (`<None Include="Fonts\UFL.txt" CopyToPublishDirectory="PreserveNewest" />`
  and the same for the notices file).
- WPF's weight matching: `SemiBold` (600), used for the hover-pill and Taskbar labels,
  resolves to Ubuntu Bold (700). Ubuntu Medium (500) is there for `FontWeight="Medium"`.
  Check the result visually (step 6); if SemiBold looks too heavy, switch those two
  templates to `Medium` only when the active font is bundled. Do not do this pre-emptively.

### Model — `Models/AppConfig.cs`

```csharp
/// <summary>
/// Widget font: "bundled:<family>" for a font shipped inside AiMeter, otherwise an installed
/// system family name. Unknown or uninstalled names fall back to Consolas at render time.
/// </summary>
[ObservableProperty]
private string _widgetFontFamily = "Consolas";
```

Older settings files have no such field; `SettingsManager.Load` leaves the default in place.

### Font catalogue — `Services/FontCatalog.cs` (new)

```csharp
public sealed record FontChoice(string Key, string DisplayName, FontFamily Family,
                                bool IsBundled, bool IsMissing = false);

public interface IFontCatalog
{
    IReadOnlyList<FontChoice> BundledFonts { get; }
    IReadOnlyList<FontChoice> InstalledFonts { get; }   // lazily enumerated, cached
    FontFamily Resolve(string? key);                     // never null; Consolas on any miss
    FontChoice ChoiceFor(string? key);                   // for the picker, incl. "(not installed)"
}
```

- Bundled families are created once:
  `new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Ubuntu")` and
  `"./Fonts/#Ubuntu Mono"`. The `#` names must match the font's typographic family name
  (name ID 16, or ID 1 if absent). Verify with a test (below), not by eye.
- Installed lookup compares against `Fonts.SystemFontFamilies` with ordinal-ignore-case on
  the `Source` and on each localized `FamilyNames` value, so a name saved on a German or
  Japanese system still resolves.
- Register as a singleton in `App.xaml.cs`. Enumerating system fonts costs about 50–200 ms
  on a full font folder, so enumerate on first use by Settings, not at startup. `Resolve` for
  a bundled key or `"Consolas"` never needs the full list; for other names it checks
  `new FontFamily(name).FamilyTypefaces` against the face actually loaded, which avoids the
  enumeration.

### Widget — `ViewModels/WidgetViewModel.cs`, both widget windows

- `WidgetViewModel` gets `public FontFamily WidgetFont => _fontCatalog.Resolve(Config.WidgetFontFamily);`
  and relays `PropertyChanged` for it when `AppConfig.WidgetFontFamily` changes, in the same
  handler that already relays `CompactRowHeight`.
- `WidgetWindow.xaml` and `DeskbandWidgetWindow.xaml`: replace `FontFamily="Consolas"` with
  `FontFamily="{Binding WidgetFont}"` and add `Typography.NumeralAlignment="Tabular"` (D5).
- Tooltips: confirm that the dark `ToolTip` style in `Styles/WidgetStyles.xaml` actually
  inherits the window font. If it renders in Segoe UI, add a `FontFamily` setter bound to the
  placement target's window (`PlacementTarget.(Window)`), since popups are a separate visual
  tree.
- Row height: change `CompactRowHeight` to use the face's own line spacing instead of the
  fixed 1.5 factor, so tall fonts don't clip and short ones don't leave gaps:
  `Math.Ceiling(Config.WidgetFontSize * 1.5 * Math.Max(WidgetFont.LineSpacing / ConsolasLineSpacing, 0.9)) + 4`,
  where `ConsolasLineSpacing` is read once from the Consolas family. With Consolas the ratio is
  exactly 1, so today's heights don't change at any slider value; a unit test pins that
  (below). The 0.9 floor stops very tight faces from squashing the bar. Relay `CompactRowHeight` and the two
  column-height properties on font changes too.
- Deskband: add `nameof(AppConfig.WidgetFontFamily)` to `DeskbandWidgetWindow.OnConfigChanged`
  so the host width is re-measured right away instead of waiting for the 2 s timer.
- Taskbar mode columns are about 28 px wide and font sizes are already clamped. Wide faces
  (Verdana, Ubuntu Bold at 9 px) may overflow. Check that every Taskbar `TextBlock` has
  `TextTrimming` or a `Viewbox`-free clamp and that nothing pushes the window past the taskbar
  height.

### Settings — `ViewModels/SettingsViewModel.cs`, `Views/SettingsWindow.xaml`

- `SettingsViewModel` exposes `FontChoices` (a `ListCollectionView` grouped by `IsBundled`,
  built from `IFontCatalog` when the window first opens) and `SelectedFont`, which reads and
  writes `Config.WidgetFontFamily` through `FontChoice.Key`. If the stored key is missing
  (D4), `ChoiceFor` returns a `FontChoice` with `IsMissing = true`. Insert it at the top of
  the installed group so the combo can show it selected.
- In the **Text** card, above **Font size**:

  ```
  Font
  [ Ubuntu Mono                       ▾]
  Ubuntu and Ubuntu Mono are included with AiMeter.
  ```

  The item template sets `FontFamily="{Binding Family}"` on each name. Group headers use the
  existing `SectionHeader`-style small caps text. Use `VirtualizingStackPanel` in the
  dropdown: 300+ installed fonts each rendering in their own face is the slow part.
- This plan works with or without the Save/Cancel plan
  (`0007-settings-preview-save-cancel.md`). `WidgetFontFamily` is a user setting, not
  runtime state, so that plan's snapshot and restore cover it with no extra work.

### Docs

- README "Aligned labels" bullet: reword to say labels line up in any font, with Consolas as
  the default and Ubuntu/Ubuntu Mono bundled. Add "font" to the list of adjustable things in
  the Compact paragraph.
- `docs/design.md` → *Delivered*: add a **Font family setting** entry after **Font size setting**.
- `CHANGELOG.md`: an *Added* entry.
- Refresh `docs/settings.png` if the Text card changes the screenshot noticeably.

## Tests — `tests/AiMeter.Tests/`

- `FontCatalogTests`
  - `Resolve(null)`, `Resolve("")`, `Resolve("No Such Font 123")` → Consolas.
  - `Resolve("bundled:Ubuntu")` and `"bundled:Ubuntu Mono"` → a family whose
    `FamilyTypefaces`/`GetTypefaces()` yields a `GlyphTypeface` loaded from the pack URI.
    Fails if the `#` name doesn't match the file's internal family name.
  - `Resolve("bundled:Unknown")` → Consolas.
  - Installed lookup is case-insensitive.
  - `ChoiceFor("No Such Font 123").IsMissing` is true and its display name ends in
    "(not installed)".
- `BundledFontResourceTests`: read `AiMeter.g.resources` from the app assembly and assert the
  five lower-cased `fonts/*.ttf` entries exist. This catches a dropped `<Resource>` glob or a
  publish setting that strips them.
- `WidgetViewModel` row-height test: for Consolas at sizes 8–18 the new `CompactRowHeight`
  equals the old `ceil(size × 1.5) + 4`; for Ubuntu it is ≥ the rendered line height.
- Settings: `SelectedFont` round-trips through `Config.WidgetFontFamily`; a settings JSON
  without the field loads as `"Consolas"`.
- WPF types need an STA thread. Follow whatever `CustomizationConverterTests` already does;
  if nothing exists, add a small `[StaFact]`-style helper.

## Steps

1. Add the five TTFs, `UFL.txt`, `THIRD-PARTY-NOTICES.md`; csproj `Resource` + publish-copy
   items; `BundledFontResourceTests`.
2. `AppConfig.WidgetFontFamily`; `IFontCatalog`/`FontCatalog` + DI registration;
   `FontCatalogTests`.
3. Widget binding: `WidgetViewModel.WidgetFont`, both window roots, tabular numerals,
   tooltip font, Deskband re-measure hook.
4. `CompactRowHeight` from line spacing + its test.
5. Settings picker (grouped, virtualized, rendered in each face, missing-font item).
6. Manual pass, at font sizes 8, 11 and 18 for each of Consolas, Ubuntu, Ubuntu Mono,
   Segoe UI and one wide face (Verdana):
   - Compact with 1 and 3 columns, Taskbar on a bottom and a left taskbar, Deskband.
   - Tooltips and the hover pill.
   - Uninstall-equivalent: hand-edit `settings.json` to a missing name → Consolas, Settings
     shows "(not installed)".
   - Single-file publish (`publish/`) on a machine without Ubuntu installed → Ubuntu renders.
7. README, design.md, CHANGELOG, screenshot.

## Risks

- **Line height and clipping.** Fonts with large ascenders (some CJK fallbacks, Cambria Math)
  could still overflow the docked Taskbar column. The clamped sizes plus trimming are the
  guard; the manual pass in step 6 is the check.
- **Deskband width churn.** A font change can change the content width a lot. The existing
  "only resize on a ≥1 px change" check already prevents loops; the extra
  `OnConfigChanged` hook only makes the update come sooner.
- **Exe size.** About +1.3 MB uncompressed, less in the compressed single-file build.
  Acceptable.
