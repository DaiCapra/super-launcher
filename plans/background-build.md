# Background build

The launcher builds the game while it is idle, so Play starts it without a build, and takes commands from outside, so an agent can press Play.

Nothing here is built yet.

## Rules

- **One build path.** A background build is Play's prepare step (`PrepareGameAsync`, the `LaunchPlan` for Run) started early. Play gives the same result whether or not it ran.
- **Stamps are the truth.** They are taken before a build and saved when it succeeds, as now. A file changed during the build leaves the tree dirty.
- **The launcher's output is its own.** Nothing else builds into the folders it builds into.
- **Play joins a build, never races one.** No build is killed to start another.

## 1. Engine stamp

`BuildStamp.Compute` reads Super's `HEAD` and `git status --porcelain -- src tools`. A second edit to a file that is already modified changes neither, so the stamp stays and Play keeps doing fast builds on a stale engine.

- Stamp Super's `src` and `tools` as `BuildStamp.Sources` stamps the game's folders: path, write time and size, `bin` and `obj` left out. Keep `HEAD` in it.
- Time it on Super's tree. If it is slow, list the files with `git ls-files -m -o --exclude-standard` and stamp only those, plus `HEAD`.
- Test: an edit to an already modified file changes the stamp.

## 2. Output folders

Now the normal slot is the game's own `bin` and `obj`, which `dotnet build`, `dotnet test` and agents also write to. The restart slot is `bin/restart`, an `--artifacts-path`.

- Both slots become artifacts paths: `artifacts/launcher/a` and `artifacts/launcher/b` under the repo root (git-ignored). `RepoPaths.RestartSlot` becomes a slot name; `ArtifactsPath` is never null.
- `OutputFolder`, `GameExe`, the stamp folder and `MissingContent` follow the slot, as they do for the restart slot now.
- `SaveFolder` stays where it is, so saves survive.
- `StopStraysAsync` looks under `artifacts/launcher` as well as `bin`.
- Publish is unchanged.
- The first Play after this is a full build. Each slot is about the size of today's `bin/restart` (618 MB for Erdenstone).
- Add `artifacts/launcher` to the Defender exclusions.

## 3. Commands from outside

A running launcher listens on a named pipe, named from a hash of the repo root. `StandardInputCommands` keeps its command table; the pipe runs the same table.

```
Super.Launcher play            # build if needed, start the game
Super.Launcher stop
Super.Launcher build           # as the Build button
Super.Launcher status          # up to date | dirty | building | failed, and the last errors
```

- A command with a launcher running sends the line, prints the launcher's log lines for that command and exits: 0 when the build succeeded (and, for `play`, the game started), 1 when not.
- No launcher running: `play` starts one and sends it the command. `build` and `status` run without a window, on the same plan and stamps, and exit.
- The exe is a WPF app, so the command form attaches to the parent's console (`AttachConsole`) to print.
- One launcher per repo: a second one started by hand brings the first to the front.
- Tests: the pipe protocol against a fake command table; exit codes.

## 4. Background builder

`BackgroundBuilder`, owned by the window.

- **Hint.** A `FileSystemWatcher` on every folder a stamp covers: the game's, the libraries', `sourceFolders`, Super's `src` and `tools`, and the project files. `bin`, `obj` and `artifacts` are ignored. An event, or a watcher error (overflow), marks the tree dirty. Changing Configuration marks it dirty too.
- **Quiet period.** Three seconds without an event, then it builds if the launcher is idle.
- **Idle** is no Play, Build or Publish running, and Mode is Run. In hot reload, `dotnet watch` builds the slot, so the builder is off.
- **Game running.** It builds the other slot, the one a restart would use, so a restart from the game starts at once. Behind a setting, since it costs frame time.
- **Priority.** The `dotnet` process runs below normal. When Play joins, it is raised to normal.
- **Play during a build.** Play waits for it, then plans again. If nothing changed in between, the plan is "up to date".
- **Failure.** The fast build's errors are shown (not hidden as on Play), no full build is tried, and it isn't run again until the stamp changes. Play at that stamp does what it does now.
- **After a build** the tree is checked again; a change during the build starts another after the quiet period.
- **Status.** A line by the Play button: Up to date, Building, Build failed (click for the log), Changed.
- **Setting.** Build in the background: Off, When no game is running (default), Always.

Tests, with a fake runner and clock: an edit builds once after the quiet period; edits during a build give one more build; Play during a build waits and doesn't build twice; a failure isn't retried at the same stamp; off in hot reload; with a game running, the other slot is built only on Always.

## 5. Games' instructions

In each game's CLAUDE.md, once 3 is in:

- `Super.Launcher build` to check that the game compiles: the build Play uses, and safe beside other builds.
- `Super.Launcher play` when asked to start the game.
- `dotnet build` and `dotnet test` still work and no longer touch what the launcher runs.

## Order

1, 2, 3, 4, 5. Each is usable alone: 2 ends the collisions, 3 gives "press Play" from an agent, 4 removes the wait.

## Open

- How long the Super stamp takes on the whole tree (1).
- Whether a low-priority build while a game runs is noticeable (4). It decides the setting's default.
- The cook tool's locks (`MSB3021`, see `LogLine`): with its own artifacts path the launcher runs its own copy, which should end them. Check after 2.
