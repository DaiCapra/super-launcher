# Settings tabs

Done: the form (File) and Overrides tabs, Erdenstone's launcher.json, live changes.

A Settings view in the launcher, like Sparrow's Unity Settings window (Game, Dev, Director, Debug, Test tabs), declared per game in `launcher.json` so any game gets it without launcher code.

## launcher.json

```jsonc
"settings": {
  "tabs": [
    { "name": "Game",     "file": "data/Settings/GameSettings.json" },
    { "name": "Dev",      "file": "data/Settings/GameSettingsDev.json", "overrides": "data/Settings/GameSettings.json" },
    { "name": "Director", "file": "data/Settings/DirectorSettings.json" },
    { "name": "Debug",    "file": "data/Settings/DebugSettings.json" },
    { "name": "Test",     "file": "data/Settings/TestSettings.json" }
  ],
  "hidden": ["kind"],                                   // keys never shown
  "choices": { "logLevel": ["Trace", "Debug", "Information", "Warning", "Error"] }
}
```

No `settings`: no Settings tab in the title bar.

## Tab kinds

- **File** (`file` only): the JSON as a form. bool → checkbox, number/string → text box (or a dropdown from `choices`), object → expander (its checkbox turns every bool under it on or off, a dash when they differ), `{r,g,b,a}` → colour swatch + text, an array of colours → a row of swatches with + (a swatch opens a picker: sliders, hex, Remove), other arrays → JSON text box. A search box filters by name and path, opening matching expanders. Edits save after 0.3 s idle, keeping key order and formatting style.
- **Overrides** (`overrides` names the truth file): Sparrow's Dev tab. Shows truth values; editing a field away from truth pins it (bold, added to `overriddenPaths`), ↺ resets it (a group's ↺ resets its pinned fields), "Reset all" copies truth, the `enabled` toggle sits in the toolbar. Unpinned fields follow truth when the tab opens.
- A missing file shows a "Create from defaults" button only for overrides (copy of truth); an unreadable file is never overwritten.

## Code

- `SettingsProfile`, `SettingsDocument` (edit by path, save keeping the text), `OverrideDocument` (pins), all tested.
- `SettingsForm` builds the fields, `SettingsPages` holds the tab kinds and `SettingsFiles` (shared open files, saved 0.3 s after the last edit), `SettingsView` is the tab strip.
- A new kind implements `ISettingsPage` and is added to `SettingsPages.Kinds`; a game picks it with `"kind"`.

## Live changes

The launcher gives every game it starts the repo's root in `{PREFIX}_SOURCE`. A game that wants live settings reads them from the repo rather than its build's copy, watches the folder and reloads on a change. Erdenstone: `LiveSettings` watches `data/Settings` and swaps `GameSettingsProvider`'s settings on the main thread; readers through `DataService` see the new values, objects kept from before don't (as in Sparrow). It prints "Settings reloaded: <files>" to the launcher's log.

## Notes

- Erdenstone applies GameSettingsDev.json only in Debug builds (`DevSettings.ReadGameJson`); the Dev tab's note says so.
