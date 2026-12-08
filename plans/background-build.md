# Background build

The launcher builds the game while it is idle, so Play starts it without a build, and takes commands from outside, so an agent can press Play.

Done: 1 (engine stamp) and 3 (commands from outside). Not started: 2 and 4.

## What it saves

Erdenstone, 2026-12-08, one run each, with other agents' builds idle.

| Build | Seconds |
|---|---|
| A fast step with nothing to do | 0.7 to 1.3 |
| A fast step that compiles | about 2 |
| Full build after one changed Super source file | 5.9 |
| Full build, both big projects changed | 9.4 |
| The same with cold build servers | 13.7 |

So 2 to 14 seconds a Play, most after a pause. The game's own start (the "Window after" line) isn't shortened and hasn't been measured.

## Rules

- A background build is Play's prepare step (`PrepareGameAsync`, Run mode) started early: same plan, same stamps, same result.
- The launcher builds into folders nothing else builds into.
- Play waits for a build that is running. No build is killed to start another.

## 1. Engine stamp

A bug today: `BuildStamp.Compute` reads Super's `HEAD` and `git status --porcelain -- src tools`. A second edit to an already modified file changes neither, so Play keeps doing fast builds on a stale engine.

- Add the write time and size of each file that `git status` lists to the stamp.
- Test: an edit to an already modified file changes the stamp.

## 2. The launcher's own output

Play's slot is the game's `bin` and `obj`, which `dotnet build`, `dotnet test` and agents also write to. A background build there would fail theirs now and then. The restart slot is already apart, in `bin/restart`.

- Play's slot becomes `bin/play`, an artifacts path as `bin/restart` is: `RepoPaths.ArtifactsPath` is never null.
- Saves stay where they are (`SaveFolder` doesn't follow the slot).
- The first Play after this is a full build, and the slot takes about 600 MB for Erdenstone.

## 3. Commands from outside

A running launcher listens on a named pipe, named from the repo root, and runs the lines it gets: `play`, `stop`, `build`, `status` and the `tab` commands of `--background`. A `--background` launcher doesn't listen.

```
Super.Launcher --send play      # build if needed, start the game
Super.Launcher --send stop
Super.Launcher --send build
Super.Launcher --send status    # the status line, and whether a game runs
```

- `--send` prints the launcher's log lines for the command and exits 0 when it worked (for `play`: the game's window showed), 1 when not, or when the launcher is busy.
- The output shows only where it is redirected, as from a script or an agent: the launcher is a window program, and a console doesn't wait for it.
- The first launcher on a repo takes the commands; a second one doesn't listen.
- No launcher running: it says so and exits 2. The caller starts the launcher and sends again.
- Tests: `RemoteControlTests`.
- With 4, `status` should also say whether the build is up to date.

## 4. Background builder

- **When.** A `FileSystemWatcher` on the repo and on Super, without `bin`, `obj` and `.git`. Three seconds after the last event, or after a change of Configuration, the launcher runs the prepare step if nothing else is running (Play, Build, Publish). The plan decides what to build; "up to date" builds nothing. A watcher error counts as an event.
- **Hot reload.** Off: `dotnet watch` builds the slot itself.
- **Game running.** It builds the slot the game isn't in, which is the one a restart uses.
- **Play during a build.** Play waits for it, then plans again.
- **Failure.** The errors are shown, no full build is tried, and nothing is built again until a file changes. Play does what it does now.
- **A change during a build.** The build finishes, then the quiet period starts again.
- **Seen as** the status text by the Play button: Building, Up to date, Build failed.
- **Setting.** A checkbox, Build in the background, on by default.

Tests, with a fake runner and clock: one build after the quiet period; a change during a build gives one more; Play during a build waits and builds nothing twice; a failure isn't retried until a change; off in hot reload; with a game running the other slot is built.

## 5. Games' instructions

In each game's CLAUDE.md, once 3 is in: `Super.Launcher --send play` when asked to start the game. `dotnet build` and `dotnet test` work as before, and no longer touch what the launcher runs.

## Order

1 is a fix on its own. 3 is on its own too. 4 needs 2.

## Open

- Whether a build is felt in a running game. If it is, the builder waits for the game to stop.

## Left out

- Stamps taken again before each step: saves one 2-second build when a change lands mid-build.
- Building below normal priority: MSBuild's reused nodes keep their own priority, so it takes a second set of nodes.
- `build` and `status` without a launcher running: `dotnet build` does that.
- One launcher per repo, and starting one from `--send play`.
- Analyzers off, one MSBuild run for all steps, no cook after a Super change: under a second each.
