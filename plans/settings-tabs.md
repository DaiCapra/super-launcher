# Settings tabs

Done: the form (File) and Overrides tabs, Erdenstone's launcher.json. Next: live changes.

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

- **File** (`file` only): the JSON as a form. bool → checkbox, number/string → text box (or a dropdown from `choices`), object → expander, `{r,g,b,a}` → colour swatch + text, arrays → JSON text box. A search box filters by name and path, opening matching expanders. Edits save after 0.3 s idle, keeping key order and formatting style.
- **Overrides** (`overrides` names the truth file): Sparrow's Dev tab. Shows truth values; editing a field away from truth pins it (bold, added to `overriddenPaths`), ↺ resets it, "Reset all" copies truth, the `enabled` toggle sits in the toolbar. Unpinned fields follow truth when the tab opens.
- A missing file shows a "Create from defaults" button only for overrides (copy of truth); an unreadable file is never overwritten.

## Code

- `SettingsProfile`, `SettingsDocument` (edit by path, save keeping the text), `OverrideDocument` (pins), all tested.
- `SettingsForm` builds the fields, `SettingsPages` holds the tab kinds and `SettingsFiles` (shared open files, saved 0.3 s after the last edit), `SettingsView` is the tab strip.
- A new kind implements `ISettingsPage` and is added to `SettingsPages.Kinds`; a game picks it with `"kind"`.

## Live changes

v1: edits apply on the next start. Later: the launcher tells a running game over stdin (`[prefix:settings] <file>`) and the game reloads what it can.

## Notes

- Erdenstone applies GameSettingsDev.json only in Debug builds (`DevSettings.ReadGameJson`), so the Dev tab says so when "Release game" is on.
