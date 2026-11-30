# Settings UI — redesign mockups

Three directions for the `SettingsWindow` redesign. All are self-contained HTML
files using the current dark palette (`#1C1C1E` / `#242426` / accent `#7C6CFF` /
save `#2ECC71`), the real setting labels, and working controls (switches, sliders
with value chips, segmented radios) so you can click through them.

Open any file directly in a browser, or serve the folder:

```
cd docs/mockups && python -m http.server 8000
# → http://localhost:8000/01-sidebar.html  (etc.)
```

| | A — Sidebar | B — Master-detail sheet | C — Refined tabs |
|---|---|---|---|
| File | `01-sidebar.html` | `02-master-detail.html` | `03-refined-tabs.html` |
| Navigation | Left icon rail (Widget / Compact / Metrics / General) + search | Flat index of all 11 sections, scroll-spy, search filters sections | Current 4 pill tabs, kept |
| Content | Cards per section, control right-aligned in each row | One continuous sheet, hairline rows (no cards) | Cards in a 2-column grid where it fits |
| Best for | Room to grow (new sections slot into the rail) | Finding any single setting fast; zero tab-hopping | Smallest diff from today's XAML; familiar |
| Watch out for | Wastes ~210 px of width; General is still a long scroll | Very long page; needs the scroll-spy to feel good | Still scroll-heavy on General |

## Shared changes in all three (vs. today)

- Checkboxes → **switch toggles**; radio groups → **segmented pills**.
- Every slider gets a **value chip** on the right and a filled track, so the
  value is readable without looking at the thumb.
- Settings become **rows**: label + hint on the left, control on the right —
  instead of stacked label / control / hint blocks.
- Footer keeps the **unsaved-changes dot** and moves Save to a filled primary
  button; Cancel becomes a quiet ghost button.
- Metrics editor rows get a **color swatch** next to the color combo and the
  live value (74% · resets in 5h) on the right.

## Notes for implementation (WPF)

- All three keep the existing edit-session semantics: changes preview live on
  the widget, **Save** commits, **Cancel** restores — the mockups only change
  chrome and density.
- The switch / segmented / slider-chip controls are small custom templates in
  `SettingsStyles.xaml`; the current hand-rolled `ComboBox`/`Button` templates
  there are the pattern to follow.
- Mockup B's scroll-spy maps to an `ItemsControl` + `ScrollViewer.ScrollChanged`
  in WPF; mockup A's rail is a `ListBox` with a custom item template.
