# Rewrite the launcher in Avalonia

Done when the Avalonia launcher does all the WPF one does on Windows, runs on Linux and macOS with the game in its own window, and the WPF project is gone.

The WPF launcher keeps working until the last step. The new app grows beside it, and both share one library.

## Decisions

- C# and .NET 10 stay. Avalonia 12 (12.2.2 is the latest).
- Same look and same tabs. No redesign, and no move to MVVM.
- "Play in launcher" is Windows only. The engine already ignores `--parent-window` elsewhere.
- Defender exclusions, the `.lnk` shortcut and taskbar grouping are Windows only, hidden or skipped elsewhere.
- Views are hidden with `IsVisible`, never taken out of the window: removing the game's host kills the game.
- Video: LibVLCSharp draws frames into a bitmap. Without LibVLC (Linux needs the system's own), the page offers "Open" instead.

## Steps

- [x] Commit the work in progress, so the port starts from a clean tree
  - 15 changed and 13 new files, including the Recorder and Recordings work

- [x] Prove game embedding in a throwaway Avalonia app on Windows
  - `NativeControlHost` in place of `HwndHost`, holding a real game through `--parent-window`
  - Check resize, maximize, keyboard focus, F10 and lone Alt, § and Ctrl+Tab
  - If this fails, stop and rethink before porting anything

- [x] Prove video playback in the same throwaway app
  - WPF's `MediaElement` has no built-in match; try `LibVLCSharp.Avalonia` 3.10.2
  - Check it works with Avalonia 12, seeks smoothly and lets the controls and popups draw correctly
  - Fallback: a still frame and "Open", which uses the system's player

- [x] Move the code with no UI into `core/Super.Launcher.Core.csproj` (`net10.0`)
  - Profiles, paths, plans, settings documents, curve maths, fuzzy match, remote control, processes
  - WPF references it; its tests move to a `net10.0` test project and pass

- [x] Put the OS differences in Core behind one `Platform` class
  - Exe suffix, publish target (`win-x64` is fixed today), path case, parent process id, open or reveal a folder, start the editor
  - Run the Core tests on Windows, Linux and macOS in CI

- [x] Add `avalonia/Super.Launcher.Avalonia.csproj` with the theme and an empty main window
  - Title bar, tabs, icons and startup arguments, including `--send` and `--background`
  - Name the exe `Super.Launcher`: stray-game cleanup spots other launchers by process name
  - `App.xaml` has about 110 trigger lines to turn into Avalonia styles
  - Bundle fonts for the text and icons that use Windows' own

- [x] Port the Play tab and the log
  - Play, Build, Stop, restarts, hot reload and Build exe, with the game in its own window
  - The log needs a replacement for `RichTextBox`: colours, filters, selection and copy, still quick with thousands of lines

- [x] Port the Game tab on Windows, from the embedding test
  - `GameHost`, `GameShortcut`, `KeyMenuBlock`, mute, record and the spinner
  - Hide "Play in launcher" on Linux and macOS

- [x] Port the Settings and Curves tabs
  - Form, overrides, colour picker, curve graph and curve editor

- [x] Port the Recorder and Recordings tabs
  - Tree, search, details, video, context menu and recording through `pwsh`

- [ ] Run it on Linux and macOS with a real game: build, play, stop, restart and Build exe
  - Needs a machine or VM for each
  - The engine carries MoltenVK and OS checks, but no game has been confirmed to run there

- [x] Compare both launchers tab by tab on Windows and fix what differs

- [x] Try the new launcher by hand with a real game
  - Keys with the game in the Game tab: § and Ctrl+Tab, F10, a lone Alt, clicking into the game and back
  - Sound in Recordings, a real recording, the taskbar button, the folder picker, Defender exclusions

- [x] Remove the WPF launcher
  - Move the new project to the root as `Super.Launcher.csproj`, so games' paths stay the same
  - Update `rebuild.ps1`, the CI workflow and the README; add a `rebuild.sh`
