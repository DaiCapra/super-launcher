using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Super.Launcher;

// Play, Build, Stop and the restarts: planning, building and running the game, and the status and progress they show.
public partial class MainWindow
{
    // Each press of Play starts a fresh log. Restarts the game asks for keep it. True once the game's window shows.
    private Task<bool> StartPlay()
    {
        if (_busy)
        {
            return Task.FromResult(false);
        }

        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _log.Restart();
        if (Embeds)
        {
            GameTab.IsChecked = true;
        }
        PlayAsync(started: started);
        return started.Task;
    }

    // Build only: the steps Run would take, with a fresh log, and no game started after them. True when it built.
    private Task<bool> StartBuild()
    {
        if (_busy)
        {
            return Task.FromResult(false);
        }

        // A running game keeps its log.
        if (_game is null)
        {
            _log.Restart();
        }
        return BuildOnlyAsync();
    }

    // Saves the settings, as each Play and Build does, and shows the launcher busy. Returns the settings to run with.
    private LaunchSettings BeginRun()
    {
        var settings = ReadSettings();
        SaveSettings();
        _stopRequested = false;
        SetBusy(true, "Checking what changed");
        return settings;
    }

    // The status a run ends on: Stopped if Stop was pressed, else status.
    private string StatusUnlessStopped(string status) => _stopRequested ? "Stopped" : status;

    // Stops the launcher's game, then games left running from the game's bin folder, such as one an earlier launcher
    // started.
    private async Task StopGamesAsync()
    {
        await StopGameAsync();
        if (_background)
        {
            return;
        }

        string binFolder = Path.Combine(_paths.GameFolder, "bin");
        foreach (int id in await Task.Run(() => RunningProcess.KillStrays(_paths.Profile.ResolvedExeName + Platform.ExecutableSuffix, binFolder)))
        {
            _log.Add($"Stopped a game that was still running (process {id})", LogKind.Warning);
        }
    }

    // The usual slot, or the restart slot while a game runs from the usual one and holds its DLLs, as hot reload's does.
    private async Task<RepoPaths> FreeSlotAsync(string configuration)
    {
        string usualFolder = (_paths with { RestartSlot = false }).OutputFolder(configuration);
        if (!await Task.Run(() => RunningProcess.RunsFrom(_paths.Profile.ResolvedExeName + Platform.ExecutableSuffix, usualFolder)))
        {
            return _paths with { RestartSlot = false };
        }

        _log.Add("A game runs from the usual build, so this one builds in the restart slot", LogKind.Step);
        return _paths with { RestartSlot = true };
    }

    private async Task<bool> BuildOnlyAsync()
    {
        var settings = BeginRun();
        // Hot reload builds nothing ahead of dotnet watch, so the build is Run's, in the configuration the mode uses.
        settings.Release = settings.Configuration == "Release";
        settings.Mode = LaunchMode.Run;

        bool built = false;
        try
        {
            // A running game holds only its copy of the build, so it's left running.
            built = await PrepareGameAsync(settings, await FreeSlotAsync(settings.Configuration), null, buildOnly: true) is not null;
        }
        catch (Exception exception) when (IsRunError(exception))
        {
            _log.Add($"Couldn't build: {exception.Message}", LogKind.Error);
        }
        finally
        {
            string status = built ? _game is null ? "Built" : "Built. Play again to run it" : "Build failed";
            SetBusy(false, StatusUnlessStopped(status), failed: !built && !_stopRequested);
        }

        return built && !_stopRequested;
    }

    private void OnRestartRequested(string statusFile, bool load)
    {
        if (_game is not { } game || !Reports(game, statusFile))
        {
            return;
        }

        if (_busy)
        {
            if (_restartingGame != game)
            {
                SetRestartStatus(game, "canceled");
            }
            return;
        }

        _log.Add(load ? "Restart requested by the game (resume)" : "Restart requested by the game (new world)", LogKind.Step);
        PlayAsync(game, load);
    }

    // Starts the game, or with current, restarts it: the new build is made while current runs, which then saves (when
    // load) and is replaced. started, when given, gets whether the game's window showed.
    private async void PlayAsync(RunningProcess? current = null, bool load = false, TaskCompletionSource<bool>? started = null)
    {
        if (_busy)
        {
            return;
        }

        var settings = BeginRun();
        settings.LoadOverride = current is null ? null : load;
        // Only hot reload's game holds a build's own files, so only it needs the other slot.
        var paths = _paths with { RestartSlot = current is not null && !_gameInRestartSlot && (_gameWatches || settings.Watches) };
        _restartingGame = current;

        bool replacing = false;
        try
        {
            if (current is null)
            {
                await StopGamesAsync();
                paths = await FreeSlotAsync(settings.Configuration);
            }
            else
            {
                SetRestartStatus(current, "Checking what changed…");
            }

            if (await PrepareGameAsync(settings, paths, current) is not { } next || _stopRequested)
            {
                return;
            }

            if (!settings.Watches)
            {
                next = next with { Game = await CopyForRunAsync(next, settings.Configuration) };
                if (_stopRequested)
                {
                    return;
                }
            }

            if (current is not null)
            {
                if ((load && !await SaveForRestartAsync(current)) || _stopRequested)
                {
                    return;
                }

                SetRestartStatus(current, "Starting the new build…");
                SetCanStop(false);
                await StopGameAsync();
            }

            _restartingGame = null;
            string? saveFolder = load ? current?.Command.Environment[_paths.Restart.SavesVariable] : null;
            await RunGameAsync(next, settings, saveFolder, started);
            replacing = true;
        }
        catch (Exception exception) when (IsRunError(exception))
        {
            _log.Add($"Couldn't {(current is null ? "start" : "restart")} the game: {exception.Message}", LogKind.Error);
        }
        finally
        {
            if (!replacing)
            {
                _restartingGame = null;
                if (current is not null && !current.HasExited)
                {
                    SetRestartStatus(current, _stopRequested ? "canceled" : "failed");
                }
                SetBusy(false, StatusUnlessStopped(current is null ? "Start failed" : "Restart failed"), failed: !_stopRequested);
                if (!_stopRequested)
                {
                    ShowGameError();
                }
            }
            // Does nothing once the window has shown. Otherwise the game didn't start.
            started?.TrySetResult(false);
        }
    }

    // Plans and builds. Null when the build failed or Stop was pressed.
    private async Task<PreparedGame?> PrepareGameAsync(LaunchSettings settings, RepoPaths paths, RunningProcess? current, bool buildOnly = false)
    {
        var (plan, planPaths) = await PlanAsync(settings, paths, current);
        if (_stopRequested)
        {
            return null;
        }

        _log.Add("");
        _log.Add(plan.Summary, LogKind.Step);
        SetBusy(true, plan.Build.Count == 0 && !buildOnly ? "Starting" : "Building");

        var buildTime = Stopwatch.StartNew();
        if (!await BuildAsync(plan, current))
        {
            return null;
        }

        double buildSeconds = buildTime.Elapsed.TotalSeconds;
        if (plan.Build.Count > 0)
        {
            _log.Add($"Built in {buildSeconds:0.0} s", LogKind.Success);
        }

        if (settings.ForceFullBuild)
        {
            LaunchForm.ClearForceFullBuild();
            SaveSettings();
        }

        return new PreparedGame(plan, buildSeconds, planPaths, plan.Game);
    }

    // Copies the build to a run folder no game is using. Returns the command that starts the game there.
    private Task<Command> CopyForRunAsync(PreparedGame next, string configuration) => Task.Run(() =>
    {
        string exe = Path.GetFileName(next.Game.FileName);
        for (int copy = 0; copy < 2; copy++)
        {
            string folder = next.Paths.RunFolder(configuration, copy);
            if (!RunningProcess.RunsFrom(exe, folder))
            {
                RunCopy.Update(next.Paths.OutputFolder(configuration), folder);
                return next.Game with { FileName = Path.Combine(folder, exe) };
            }
        }

        throw new IOException("Games are running from both run folders. Close one and try again.");
    });

    // The plan for paths. A restart that may reuse the running game's slot does, when that slot needs no build.
    private Task<(LaunchPlan Plan, RepoPaths Paths)> PlanAsync(LaunchSettings settings, RepoPaths paths, RunningProcess? current)
    {
        string configuration = settings.Configuration;
        bool mayReuseCurrent = current is not null && !_gameWatches && !settings.Watches && !settings.ForceFullBuild;
        bool currentSlot = _gameInRestartSlot;
        return Task.Run(async () =>
        {
            // The stamp runs git, and the plan below reads every source file, so they run side by side. Awaited rather
            // than read with .Result, so a failure reaches the caller as itself.
            var stampTask = Task.Run(() => BuildStamp.Compute(paths));
            var sources = Task.Run(() => LaunchPlan.Sources(paths, configuration));
            string stamp = await stampTask;
            if (mayReuseCurrent)
            {
                var active = paths with { RestartSlot = currentSlot };
                var reuse = CreatePlan(active, active == paths ? await sources : LaunchPlan.Sources(active, configuration));
                if (reuse.Build.Count == 0)
                {
                    return (reuse, active);
                }
            }

            return (CreatePlan(paths, await sources), paths);

            LaunchPlan CreatePlan(RepoPaths slot, SourceState slotSources) => LaunchPlan.Create(settings, slot, new LaunchState(
                stamp,
                BuildStamp.Read(slot.BuildStampFile(configuration)),
                BuildStamp.Read(slot.RestoreStampFile),
                slot.MissingContent(configuration),
                slotSources), restarting: current is not null);
        });
    }

    // Runs the plan's build, then its full build if the fast one failed. A restart shows each step in the game.
    private async Task<bool> BuildAsync(LaunchPlan plan, RunningProcess? current)
    {
        Action<string>? showStep = current is null ? null : label => SetRestartStatus(current, $"{label}…");
        bool built = await RunStepsAsync(plan.Build, plan, showStep);
        if (!built && !_stopRequested && plan.Fallback.Count > 0)
        {
            _log.Add("Fast build failed, trying a full build", LogKind.Warning);
            built = await RunStepsAsync(plan.Fallback, plan, showStep);
        }
        return built;
    }

    private async Task<bool> SaveForRestartAsync(RunningProcess current)
    {
        var save = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _restartSave = save;
        try
        {
            if (current.HasExited || !SetRestartStatus(current, "save"))
            {
                return false;
            }
            bool saved = await save.Task.WaitAsync(TimeSpan.FromSeconds(15));
            if (!saved && !_stopRequested)
            {
                _log.Add("Restart canceled because the current game could not be saved", LogKind.Error);
            }
            return saved;
        }
        catch (TimeoutException)
        {
            _log.Add("Timed out waiting for the current game to save", LogKind.Error);
            return false;
        }
        finally
        {
            _restartSave = null;
        }
    }

    // Whether game is the run that reports through statusFile, so a line from an older run doesn't act on a newer one.
    private bool Reports(RunningProcess? game, string statusFile) =>
        game?.Command.Environment[_paths.Restart.StatusVariable] == statusFile;

    private bool SetRestartStatus(RunningProcess game, string status)
    {
        try
        {
            File.WriteAllText(game.Command.Environment[_paths.Restart.StatusVariable]!, status);
            return true;
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            _log.Add($"Couldn't report restart progress: {exception.Message}", LogKind.Warning);
            return false;
        }
    }

    private async Task RunGameAsync(PreparedGame next, LaunchSettings settings, string? saveFolder, TaskCompletionSource<bool>? started)
    {
        bool watches = settings.Watches;
        var (command, embedded) = await EmbedAsync(next.Game);
        string statusFile = Path.Combine(_paths.GameFolder, "obj", $"restart-{Guid.NewGuid():N}.status");
        Directory.CreateDirectory(Path.GetDirectoryName(statusFile)!);
        command = command with
        {
            Environment = new Dictionary<string, string?>(command.Environment)
            {
                [_paths.Restart.StatusVariable] = statusFile,
                [_paths.Restart.SavesVariable] = saveFolder ?? next.Paths.SaveFolder(settings.Configuration),
                [TaskbarGroup.Variable] = TaskbarGroup.Id(_paths.Profile),
            },
        };
        _log.Add($"> {command}", LogKind.Step);
        int reportedError = 0;
        RunningProcess game;
        try
        {
            var clock = Stopwatch.StartNew();
            game = RunningProcess.Start(command, line =>
            {
                if (_log.AddOutput(line, watches ? $"[{clock.Elapsed.TotalSeconds,5:0.0}s] " : "") == LogKind.Error)
                {
                    // dotnet watch can stay alive after a build or its game has failed, so its errors show at once.
                    if (watches)
                    {
                        Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            if (!_busy && !_stopRequested && Reports(_game, statusFile))
                            {
                                ShowGameError();
                            }
                        });
                    }
                    else
                    {
                        Volatile.Write(ref reportedError, 1);
                    }
                }
                OnGameLine(line, statusFile);
            });
        }
        catch (Win32Exception exception)
        {
            _log.Add($"Couldn't start {command.FileName}: {exception.Message}", LogKind.Error);
            SetBusy(false, "Start failed", failed: true);
            ShowGameError();
            return;
        }

        _game = game;
        _gameWatches = watches;
        _gameWindowShown = false;
        _gameView.Start();
        _gameInRestartSlot = next.Paths.RestartSlot;
        SetBusy(false, watches ? "Hot reload running. Stop ends dotnet watch and the game." : "Game running");

        // dotnet watch starts the game as its own child, so only a direct run can be timed to its window.
        double? windowSeconds = watches ? null
            : await game.WaitForWindowAsync(TimeSpan.FromSeconds(60), WindowShown(embedded));
        if (windowSeconds is { } elapsed)
        {
            _log.Add($"Window after {elapsed:0.0} s (build {next.BuildSeconds:0.0} s, total {next.BuildSeconds + elapsed:0.0} s)", LogKind.Success);
        }
        // dotnet watch's game can't be waited for, so a hot reload start counts once watch runs.
        started?.TrySetResult(watches || windowSeconds.HasValue);

        int code = await game.WaitAsync();
        if (_restartingGame == game)
        {
            _restartSave?.TrySetResult(false);
        }
        try
        {
            File.Delete(statusFile);
        }
        catch (Exception exception) when (IsFileError(exception))
        {
        }
        bool openedWindow = windowSeconds.HasValue || (_game == game && _gameWindowShown);
        bool failed = GameExit.Failed(code, watches, openedWindow, reportedError: Volatile.Read(ref reportedError) != 0);
        string exitMessage = $"{(watches ? "dotnet watch" : "Game")} exited with code {code}";
        _log.Add(exitMessage, failed ? LogKind.Error : LogKind.Step);
        if (_game == game)
        {
            _game = null;
            SetBusy(_busy, _busy ? StatusText.Text ?? "" : failed ? exitMessage : "Ready", failed: !_busy && !_stopRequested && failed);
            if (!_busy && !_stopRequested && failed)
            {
                ShowGameError();
            }
        }
    }


    // Acts on the restart requests and save results in a line of the game's output. Called on a pool thread.
    private void OnGameLine(string line, string statusFile)
    {
        if (_paths.Restart.Parse(line) is { } load)
        {
            Dispatcher.UIThread.InvokeAsync(() => OnRestartRequested(statusFile, load));
        }
        if (_paths.Restart.ParseSaveResult(line) is { } saved)
        {
            Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (Reports(_restartingGame, statusFile))
                {
                    _restartSave?.TrySetResult(saved);
                }
            });
        }
    }

    // Runs the steps in order. False when one fails or Stop was pressed.
    private async Task<bool> RunStepsAsync(IReadOnlyList<Command> steps, LaunchPlan? plan, Action<string>? showStep = null)
    {
        foreach (var step in steps)
        {
            if (_stopRequested)
            {
                return false;
            }
            showStep?.Invoke(step.Label);
            _log.Add($"{step.Label}: {step}", LogKind.Step);
            RunningProcess running;
            try
            {
                // A quiet step still shows warnings, such as MSBuild retrying a copy onto a locked DLL.
                running = RunningProcess.Start(step, line =>
                {
                    if (!step.Quiet || LogLine.Classify(line) == LogKind.Warning)
                    {
                        _log.AddOutput(line);
                    }
                });
            }
            catch (Win32Exception exception)
            {
                _log.Add($"Couldn't start {step.FileName}: {exception.Message}", LogKind.Error);
                return false;
            }

            _step = running;
            var time = Stopwatch.StartNew();
            int code = await running.WaitAsync();
            _step = null;
            if (_stopRequested)
            {
                _log.Add("Stopped", LogKind.Warning);
                return false;
            }

            _log.Add($"  {time.Elapsed.TotalSeconds:0.0} s", LogKind.Step);

            if (code != 0)
            {
                _log.Add($"{step.Label} failed with code {code}", step.Quiet ? LogKind.Warning : LogKind.Error);
                return false;
            }

            if (step.WritesStamp && plan is not null)
            {
                BuildStamp.Write(plan.StampFile, plan.Stamp);
            }

            foreach (var (file, stamp) in step.SourceStamps ?? new Dictionary<string, string>())
            {
                BuildStamp.Write(file, stamp);
            }
        }

        return true;
    }


    private async void Stop() => await StopAsync();

    // The footer's one button: Build while nothing runs, Stop while a build, start or game does.
    private void BuildOrStop()
    {
        if (_busy || _game is not null)
        {
            Stop();
        }
        else
        {
            StartBuild();
        }
    }

    private async Task StopAsync()
    {
        _stopRequested = true;
        bool cancelRestart = _restartingGame is not null;
        _restartSave?.TrySetResult(false);
        var step = _step;
        if (step is not null)
        {
            await Task.Run(step.Kill);
        }

        if (!cancelRestart)
        {
            await StopGameAsync();
        }
    }

    private async Task StopGameAsync()
    {
        var game = _game;
        bool recording = _recordingVideo is not null;
        _game = null;
        SetCanStop(_busy);
        if (game is not null)
        {
            // The view clears at once; the kill can take a moment.
            GameHost.IsVisible = false;
            RestoreLauncherFocus();
            if (recording)
            {
                await VideoSavedAsync(game);
            }

            await Task.Run(game.Kill);
            if (!_busy)
            {
                SetBusy(false, "Stopped");
            }
            ShowGameSpinner();
        }
    }

    private void SetCanStop(bool canStop)
    {
        _canStop = canStop;
        GameStopButton.IsEnabled = canStop;
        ShowGamePlaying();
    }

    internal void SetBusy(bool busy, string status, bool failed = false)
    {
        _busy = busy;
        StatusText.Text = status;
        PlayButton.IsEnabled = !busy;
        BuildExeButton.IsEnabled = !busy;
        RunExeButton.IsEnabled = !busy;
        ShowGameSpinner();
        SetCanStop(busy || _game is not null);
        // Opacity, not IsVisible: the footer keeps its height while nothing is busy.
        Progress.Opacity = busy ? 1 : 0;
        Progress.IsIndeterminate = busy;
        _taskbar.Show(busy, _game is not null, failed, status);
    }

    // Leaves the Game tab for the log, with its errors shown.
    private void ShowGameError()
    {
        if (GameTab.IsChecked != true)
        {
            return;
        }

        PlayTab.IsChecked = true;
        _log.ShowErrors();
    }

    // What waits for the game's window. Inside the launcher it's the host's: Windows says when a game's window is a
    // child of the host. Otherwise a direct run on Windows is found by its main window. Linux and macOS have no way to
    // see another process's window, so the game counts as shown once it has run three seconds without exiting: long
    // enough to be past its start-up, short enough to feel like a window time. A game that exits sooner never showed one.
    private Func<bool>? WindowShown(bool embedded)
    {
        if (embedded)
        {
            return () => GameHost.HasGame;
        }

        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        var running = Stopwatch.StartNew();
        return () => running.Elapsed >= TimeSpan.FromSeconds(3);
    }
}
