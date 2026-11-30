# Settings window: master-detail "settings sheet" redesign (mockup B) — plan

**Date:** 2026-11-30
**Baseline:** `cfb64d0`
**Status:** Implemented 2026-11-30 — plan rev 1 commit `feb6842`; steps: `d78840b`, `deaee99`,
`9215772`, `8429f3f`, `701c5f9`; review fixes: `1b5da0f`, `cf255de`.
The Manual checks below (visual pass, search/s/spy behaviour, resize, onboarding step 4) and
the `docs/settings.png` refresh are not done; they need a running app and remain for the user.

## Revision log

| Rev | Date | Change |
|---|---|---|
| 1 | 2026-11-30 | Review fixes: `SliderField` gains tick snapping (Bars per Column's integer stepping was lost in the control swap); search matches the section's full visible text incl. segmented-option labels, per the approved mockup (test updated: "quota" → Alerts **and** Colors); spy skips filtered-out sections, `SelectedSection` starts at the first section and falls back to the first visible match, search cleared on reopen; Updates rows keep the install-unavailable hint; docs step covers every "Settings → General → …" cross-reference (README/design.md/OnboardingWindow); style inventory and VM naming corrected; dead implicit `TabControl`/`TabItem` styles removed. |
**Out of scope:** changing what any setting *does* (edit-session semantics, live preview,
Save/Cancel all stay); adding/removing/reordering settings; light theme; per-section
deep links from the tray; "Reset to defaults".

## Overview

Replace the four-tab `SettingsWindow` with the master-detail layout from mockup B: a left
index listing all eleven sections (with a search box), and a right-hand single scrollable
sheet where every setting is a row — label + hint on the left, control on the right. The
footer (unsaved-changes dot, **Cancel** / **Save**, confirm bar) moves into the right column
under the sheet. This is a chrome/layout change only: every existing binding, command and
behaviour (the edit session — `BeginEditSession()` on open, `Save`/`Cancel`/`Discard`/
`KeepEditing` commands, confirm bar, Esc / Ctrl+S) is reused
as-is.

## Where things stand

- `Views/SettingsWindow.xaml` — 660×560 window, `TabControl` with pill tabs (Widget /
  Compact / Metrics / General, template in `Styles/SettingsStyles.xaml`), one
  `ScrollViewer` per tab, `SectionCard` borders, and per-control
  label + `StackPanel` + hint stacking. Footer grid holds the dirty dot, Cancel/Save and
  the confirm-bar overlay.
- `Styles/SettingsStyles.xaml` is merged by four windows: `SettingsWindow`,
  `OnboardingWindow`, `UpdateWindow` and (via the editor) `MetricOptionsEditor`. Implicit
  styles there are therefore shared — new looks must be **keyed styles or new control
  types**, not edits to the implicit `CheckBox`/`RadioButton`/`TextBox`/`ComboBox`/`Button`
  styles (there is no implicit `TextBlock` style, only the keyed `SectionHeader`/`HintText`).
  The implicit `TabControl`/`TabItem` styles (SettingsStyles.xaml:156–201) serve only
  `SettingsWindow` and become dead code once the `TabControl` is removed — delete them
  (step 1).
- `ViewModels/SettingsViewModel.cs` (488 lines) — `Config` passthrough bindings,
  `MetricOptions`, `Accounts`, `Updates`, `FontChoices`, commands `Save/Cancel/Discard/
  KeepEditing/RequestClose/RunSetupAgain/...`, `HasChanges`. No navigation concept exists.
- `Views/Controls/MetricOptionsEditor.xaml` — per-metric rows: CheckBox + value text,
  then Label TextBox + Color ComboBox. Shared with onboarding step 4.
- Tests: `SettingsViewModelTests`, `SettingsViewModelStartupTests`,
  `SettingsViewModelCustomizationTests`, `SettingsViewModelResyncTests`,
  `SettingsEditSessionTests` — all bind against the VM, not the XAML, so they should pass
  unchanged.

## Decisions

| # | Decision |
|---|---|
| D1 | Window becomes 900×620 (MinWidth 780, MinHeight 520), two columns: 236 px index + content column (sheet `ScrollViewer` + footer). The `TabControl` is removed. |
| D2 | Eleven sections with stable ids: `appearance`, `text`, `layout`, `compact`, `metrics`, `behavior`, `colors`, `alerts`, `updates`, `accounts`, `diagnostics`. Content is today's tabs re-flowed: Widget → Appearance/Text/Layout, Compact → Compact bars, Metrics → Metrics shown, General → Behavior/Colors/Alerts/Updates/Accounts/Diagnostics. |
| D3 | All new styles are keyed or new control types in `SettingsStyles.xaml`; implicit styles untouched so `OnboardingWindow` and `UpdateWindow` are unaffected. The `MetricOptionsEditor` restyle is intentional — onboarding step 4 inherits it. |
| D4 | Controls: CheckBox → `ToggleButton` with keyed style `SwitchToggle` (accent when on); radio groups → existing `RadioButton`s inside a keyed `SegmentedGroup` border with keyed `SegmentedRadioButton` template (no bullet, accent pill when checked) so the `EnumToBooleanConverter` bindings stay; each Slider + value TextBlock pair → a new `SliderField` UserControl (see below). |
| D5 | Row pattern in XAML: a two-column `Grid` per setting with keyed styles `RowLabel` / `RowHint`; control right-aligned in column 2. Section = header (accent uppercase title + grey hint) + rows. No more cards — hairline hover background on rows, matching the mockup. |
| D6 | Navigation model in the VM: `IReadOnlyList<SectionInfo> Sections`, `SectionInfo? SelectedSection` (initialized to `Sections[0]`), `string SearchText`. `SectionInfo` = record `(Id, Title, Hint, Icon, SearchText)` where `SearchText` = the section's **full visible text** — title, hint, all row labels, and segmented-option labels — matching the approved mockup, which matches a section's entire text content. So "quota" finds Alerts ("Notify when quota is low") *and* Colors (Pace option "color by remaining quota vs. time to reset"). |
| D7 | Search box (top of the index) filters the index via a `CollectionViewSource` filter on `SectionInfo.SearchText` and hides non-matching sheet sections in code-behind; no matches → a "No settings match …" hint row in the sheet. When the filter removes `SelectedSection`, it falls back to the first visible match. `ShowOrActivate()` clears `SearchText` so a reopened window always starts unfiltered (the window is a singleton and its state persists across hide/show). |
| D8 | Scroll-spy lives in `SettingsWindow.xaml.cs`: on `ScrollChanged`, select the last **visible** section whose top is within 80 px of the viewport top — sections hidden by the search filter are skipped (a collapsed element would otherwise win the "last top ≤ threshold" test and highlight an invisible index entry); suppress updates for ~400 ms while a programmatic `BringIntoView` from an index click is in flight. |
| D9 | Footer (dirty chip, Cancel, Save) and the confirm bar move into the content column; their bindings and commands are unchanged. |
| D10 | Metrics section keeps using `MetricOptionsEditor`, restyled to the row pattern: switch + name + live value on the first line; Label TextBox + color swatch + ComboBox on the second. |
| D11 | Esc / Ctrl+S / X-button handling in `SettingsWindow.xaml.cs` is unchanged. |

## Design

### Window layout sketch

```xml
<Window Width="900" Height="620" MinWidth="780" MinHeight="520" Background="#1C1C1E" ...>
  <Grid>
    <Grid.ColumnDefinitions>
      <ColumnDefinition Width="236"/>
      <ColumnDefinition Width="*"/>
    </Grid.ColumnDefinitions>

    <!-- index -->
    <Grid Grid.Column="0" Background="#161618">
      <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/></Grid.RowDefinitions>
      <TextBlock Grid.Row="0" Text="Settings" FontSize="16" FontWeight="Bold" Margin="22,18,0,12"/>
      <TextBox Grid.Row="1" Text="{Binding SearchText, UpdateSourceTrigger=PropertyChanged}" .../>  <!-- search -->
      <ListBox Grid.Row="2" ItemsSource="{Binding SectionsView}" SelectedItem="{Binding SelectedSection}"
               ItemTemplate=...icon + title.../>
    </Grid>

    <!-- content column -->
    <Grid Grid.Column="1">
      <Grid.RowDefinitions><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
      <ScrollViewer Grid.Row="0" x:Name="SheetScroll" VerticalScrollBarVisibility="Auto"
                    ScrollChanged="OnSheetScrollChanged" Padding="34,22,34,26">
        <StackPanel x:Name="SectionsHost">
          <!-- one element per section, Tag = section id, e.g. -->
          <StackPanel Tag="appearance"> ...header + rows... </StackPanel>
          ...
        </StackPanel>
      </ScrollViewer>
      <Grid Grid.Row="1"> ...existing footer: dirty dot, Cancel, Save + confirm bar... </Grid>
    </Grid>
  </Grid>
</Window>
```

### New styles / controls in `Styles/SettingsStyles.xaml` and `Views/Controls/`

- `SliderField` (`Views/Controls/SliderField.xaml(.cs)`, new UserControl):

  ```csharp
  public partial class SliderField : UserControl
  {
      public static readonly DependencyProperty ValueProperty =
          DependencyProperty.Register(nameof(Value), typeof(double), typeof(SliderField),
              new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));
      public static readonly DependencyProperty MinimumProperty = ...;
      public static readonly DependencyProperty MaximumProperty = ...;
      public static readonly DependencyProperty StringFormatProperty = ...; // e.g. "{0:P0}", "{0:0}px", "{0}"
      public static readonly DependencyProperty TickFrequencyProperty = ...;  // default 1, passed to the inner Slider
      public static readonly DependencyProperty IsSnapToTickEnabledProperty = ...;  // default false, passed to the inner Slider
      // template: horizontal Grid [ Slider | chip TextBlock bound to Value with StringFormat ]
      // chip shows value live; slider track fill via a small attached behavior or a
      // LinearGradient background updated in OnValueChanged (same trick as the mockup)
  }
  ```

  Usage replaces every `StackPanel`+`Slider`+`TextBlock` trio:
  `<controls:SliderField Value="{Binding Config.WidgetOpacity}" Minimum="0.1" Maximum="1" StringFormat="{}{0:P0}" Width="270"/>`.
  **Bars per Column keeps its integer snapping** (today `IsSnapToTickEnabled="True"
  TickFrequency="1"`, SettingsWindow.xaml:175–176 — `Config.BarsPerColumn` is an int, so
  without snapping the chip shows a fractional value the config silently rounds):
  `<controls:SliderField Value="{Binding Config.BarsPerColumn}" Minimum="1" Maximum="20" IsSnapToTickEnabled="True" TickFrequency="1" StringFormat="{}{0}" Width="270"/>`.
- `SwitchToggle` — keyed style on `ToggleButton`: 40×22 pill, white knob, accent when
  `IsChecked`. Applied per site: `<ToggleButton Style="{StaticResource SwitchToggle}" IsChecked="{Binding Config.WidgetVisible}"/>`.
- `SegmentedGroup` — keyed style on `Border` (dark inset background, radius 8, padding 3);
  `SegmentedRadioButton` — keyed style on `RadioButton` whose template is just a padded
  `ContentPresenter` in a rounded rect, accent background when `IsChecked`. Existing
  `EnumToBooleanConverter` bindings plug straight in.
- `RowLabel`, `RowHint` — keyed `TextBlock` styles (white 600 / grey 11.5 wrap).
- Keep the existing implicit `CheckBox`/`RadioButton`/`TextBox`/`ComboBox`/`Button` styles
  for the other three windows (D3).

### View model additions (`SettingsViewModel.cs`)

```csharp
public sealed record SectionInfo(string Id, string Title, string Hint, string Icon, string SearchText);

public IReadOnlyList<SectionInfo> Sections { get; }          // built once, 11 entries in D2 order
public ICollectionView SectionsView { get; }                 // CollectionViewSource over Sections, Filter on SearchText
[ObservableProperty] private SectionInfo? _selectedSection;  // set to Sections[0] after construction; set by scroll-spy and index clicks; falls back to the first visible match when filtering
[ObservableProperty] private string _searchText = "";
```

- `SearchText` setter refreshes `SectionsView.Refresh()`; the view (code-behind) applies
  the same predicate to sheet sections' `Visibility`.
- `SelectedSection` setter raises `PropertyChanged`; the `ListBox` binds to it, so
  programmatic spy updates highlight the index too.
- Icon: a `Path.Data` string per section (simple stroke glyphs, as in the mockup); the
  item template is `Path Data="{Binding Icon}"` + `TextBlock Text="{Binding Title}"`.

### Code-behind navigation (`SettingsWindow.xaml.cs`)

- `OnIndexSelectionChanged` (or a VM command) → find the section element
  (`SectionsHost` child with `Tag == id`, via `LogicalTreeHelper` or a prebuilt
  `Dictionary<string, FrameworkElement>` built in `Loaded`) → `element.BringIntoView()`;
  set `_suppressSpy` + `DispatcherTimer` 400 ms.
- `OnSheetScrollChanged` → if `_suppressSpy`, return; compute the section whose
  `TranslatePoint` top is the greatest ≤ `SheetScroll.VerticalOffset + 80` →
  `vm.SelectedSection = that` (guard against no-op sets).
- `vm.PropertyChanged(SearchText)` → for each section element, `Visibility = searchText
  matches element's Tag-section SearchText ? Visible : Collapsed`; toggle the empty-state
  hint; scroll to top. If `SelectedSection` is now hidden, set it to the first visible
  section; the spy skips Collapsed sections (D8).

### Section content mapping

| Section | Source today | Rows (label — control) |
|---|---|---|
| appearance | Widget → APPEARANCE | Widget opacity — SliderField + SwitchToggle (OpacityEnabled); Background opacity — SliderField; Widget padding — SliderField |
| text | Widget → TEXT | Font — existing grouped ComboBox; Font size — SliderField; Show numeric values — SwitchToggle + hint |
| layout | Widget → LAYOUT | Layout mode — SegmentedGroup × 3 (Compact/Taskbar/Deskband, Deskband `IsEnabled` bound as today) + deskband hints; Bar orientation — SegmentedGroup × 3 + hint; Show the widget — SwitchToggle + hint |
| compact | Compact tab | Bars per column (snapping on, tick 1) / Column gap / Bar width / Cell gap — SliderField each with hint |
| metrics | Metrics tab | `MetricOptionsEditor` restyled (D10) + empty-state hint |
| behavior | General → GENERAL | Launch at Windows startup — SwitchToggle (+ other-copy warning block unchanged); Show over fullscreen — SwitchToggle + hint; Run setup again — Button + hint |
| colors | General → COLORS | Bar color mode — SegmentedGroup × 3 (Threshold/Progressive/Pace) + lead hint + override hint |
| alerts | General → ALERTS | Enable notifications — SwitchToggle; Notify low — SwitchToggle + SliderField (threshold) in one row; exhausted — SwitchToggle; reset — SwitchToggle; dependent rows keep `IsEnabled` binding |
| updates | General → UPDATES | Current version / Last checked / Status — key-value rows; auto-check — SwitchToggle + hint; Check now / Open update — existing buttons row; install-unavailable reason — conditional hint kept as-is (SettingsWindow.xaml:301–315) |
| accounts | General → ACCOUNTS | existing `Accounts` ItemsControl rows (button + status + hint), unchanged bindings |
| diagnostics | General → DIAGNOSTICS | Open logs folder — Button + path hint |

## Steps

1. Add `SliderField` control + keyed styles (`SwitchToggle`, `SegmentedGroup`,
   `SegmentedRadioButton`, `RowLabel`, `RowHint`, section header/row hover) to
   `SettingsStyles.xaml`. No implicit style changes (D3). Delete the now-dead implicit
   `TabControl`/`TabItem` styles (SettingsStyles.xaml:156–201 — `SettingsWindow` is their
   only consumer).
2. VM: `SectionInfo`, `Sections`, `SectionsView`, `SelectedSection`, `SearchText`.
3. Rewrite `SettingsWindow.xaml` to the two-column layout; move each tab's content into
   its section element unchanged binding-wise, swapping CheckBox→SwitchToggle,
   radios→segmented, slider pairs→`SliderField`, and label/hint TextBlocks→`RowLabel`/`RowHint`.
   Move the footer + confirm bar into the content column (D9). Set window size (D1).
4. `SettingsWindow.xaml.cs`: section element map, index-click → `BringIntoView`,
   scroll-spy with suppression, search → section visibility + empty hint. Keep
   `OnClosing`/`OnPreviewKeyDown` as-is (D11).
5. Restyle `MetricOptionsEditor.xaml` to the row pattern (D10): switch + name + value
   line, label/swatch/combo line. Verify onboarding step 4 still reads well.
6. Run the full test suite; fix only what the refactor broke (bindings should be untouched).
7. Docs: `docs/design.md` (Settings description), `README.md` Settings section,
   `CHANGELOG.md` under Unreleased → Changed, and refresh `docs/settings.png`. Also
   update every "Settings → General → …" cross-reference — the General tab no longer
   exists: README.md:64, 148, 151, 179; docs/design.md:230; and the onboarding hint
   OnboardingWindow.xaml:63 ("…later from Settings → General." → "…later from
   Settings → Behavior."). "Settings → Metrics" / "Settings → Text" references stay
   valid (sections are "Metrics shown" and "Text").

## Tests

- New `SettingsSectionNavigationTests`:
  - `Sections` contains exactly the 11 ids in D2 order.
  - `SearchText` filter: "opacity" matches only `appearance`; "quota" matches `alerts`
    and `colors` (segmented-option text counts, per the approved mockup);
    case-insensitive; empty query shows all; no-match yields an empty view.
  - `SelectedSection` setter raises `PropertyChanged` once per real change.
- Existing suites must pass unmodified — `SettingsViewModelTests`,
  `SettingsViewModelStartupTests`, `SettingsViewModelCustomizationTests`,
  `SettingsViewModelResyncTests`, `SettingsEditSessionTests` (the refactor must not
  change any binding path or command name).
- XAML layout itself has no test harness in this repo; cover it in Manual checks.

## Manual checks

- Open Settings: index shows 11 sections; clicking one scrolls the sheet and highlights
  the index item; scrolling by hand moves the highlight (spy).
- Search "opacity" → only Appearance visible in index and sheet; search "quota" →
  Alerts and Colors visible (option text matches); clear → all back;
  search "zzz" → empty-state hint, no phantom index highlight. Close with a filter
  active, reopen → filter cleared.
- Drag each slider: chip updates, widget previews live, dirty dot appears; Cancel
  restores; Save persists. Bars per Column snaps to whole numbers — the chip never
  shows a decimal. X with changes → confirm bar (Save/Discard/Keep editing);
  Esc and Ctrl+S behave as today.
- Switch toggles show accent when on; segmented groups (layout / orientation / color
  mode) select correctly and preview; Deskband segment disabled state unchanged.
- Metrics: tick/rename/recolor previews live; swatch matches combo; empty state hint
  when no metrics.
- Resize down to 780×520: no clipped controls, sheet scrolls, index intact.
- Onboarding (Run setup again) step 4 metrics editor renders in the new row style;
  Update window and onboarding otherwise unchanged (implicit styles untouched).
- Refresh `docs/settings.png` with the new look.
