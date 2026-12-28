using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Avalonia.Threading;

namespace Super.Launcher;

// Play, Build, Stop and the restarts: planning, building and running the game, and the status and progress they show.
public partial class MainWindow
{
    // A game that built: how long the build took, the paths (slot) it built in and the command that starts it.
    private sealed record PreparedGame(double BuildSeconds, RepoPaths Paths, Command Game);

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
        _builder.Reset();
        SetBusy(true, "Checking what changed");
        return settings;
    }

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
        foreach (int id in await Task.Run(() => RunningProcess.KillStrays(_paths.ExeFile, binFolder)))
        {
            _log.Add($"Stopped a game that was still running (process {id})", LogKind.Warning);
        }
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
            built = await PrepareGameAsync(settings, await _builder.FreeSlotAsync(settings.Configuration), null, buildOnly: true) is not null;
        }
        catch (Exception exception) when (Failure.IsRun(exception))
        {
            _log.Add($"Couldn't build: {exception.Message}", LogKind.Error);
        }
        finally
        {
            string status = built ? _game is null ? "Built" : "Built. Stop and play to run it" : "Build failed";
            SetBusy(false, _builder.StatusUnlessStopped(status), failed: !built && !_builder.StopRequested);
        }

        return built && !_builder.StopRequested;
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
    private async void PlayAsync(RunningGame? current = null, bool load = false, TaskCompletionSource<bool>? started = null)
    {
        if (_busy)
        {
            return;
        }

        var settings = BeginRun();
        settings.LoadOverride = current is null ? null : load;
        _restartingGame = current;

        bool replacing = false;
        try
        {
            if (await PrepareStartAsync(settings, current, load) is { } next)
            {
                _restartingGame = null;
                await RunGameAsync(next, settings, load ? current?.SaveFolder : null, started);
                replacing = true;
            }
        }
        catch (Exception exception) when (Failure.IsRun(exception))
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
                    SetRestartStatus(current, _builder.StopRequested ? "canceled" : "failed");
                }
                SetBusy(false, _builder.StatusUnlessStopped(current is null ? "Start failed" : "Restart failed"), failed: !_builder.StopRequested);
                if (!_builder.StopRequested)
                {
                    ShowGameError();
                }
            }
            // Does nothing once the window has shown. Otherwise the game didn't start.
            started?.TrySetResult(false);
        }
    }

    // Everything before the new game can start: no old game in its way, and its build in a folder it can run from. Null
    // when that failed or Stop was pressed.
    private async Task<PreparedGame?> PrepareStartAsync(LaunchSettings settings, RunningGame? current, bool load)
    {
        RepoPaths slot;
        if (current is null)
        {
            await StopGamesAsync();
            slot = await _builder.FreeSlotAsync(settings.Configuration);
        }
        else
        {
            // Only hot reload's game holds a build's own files, so only it needs the other slot.
            slot = _paths with { RestartSlot = !current.InRestartSlot && (current.Watches || settings.Watches) };
            SetRestartStatus(current, "Checking what changed…");
        }

        if (await PrepareGameAsync(settings, slot, current) is not { } next || _builder.StopRequested)
        {
            return null;
        }

        if (!settings.Watches)
        {
            next = next with { Game = await GameBuilder.CopyForRunAsync(next.Game, next.Paths, settings.Configuration) };
            if (_builder.StopRequested)
            {
                return null;
            }
        }

        return current is null || await EndForRestartAsync(current, load) ? next : null;
    }

    // Has current save, with load, and stops it. False when it couldn't save or Stop was pressed, which leaves it running.
    private async Task<bool> EndForRestartAsync(RunningGame current, bool load)
    {
        if ((load && !await SaveForRestartAsync(current)) || _builder.StopRequested)
        {
            return false;
        }

        SetRestartStatus(current, "Starting the new build…");
        SetCanStop(false);
        await StopGameAsync();
        return true;
    }

    // Plans and builds. Null when the build failed or Stop was pressed.
    private async Task<PreparedGame?> PrepareGameAsync(LaunchSettings settings, RepoPaths paths, RunningGame? current, bool buildOnly = false)
    {
        var (plan, planPaths) = await _builder.PlanAsync(settings, paths, current);
        if (_builder.StopRequested)
        {
            return null;
        }

        _log.Add("");
        _log.Add(plan.Summary, LogKind.Step);
        SetBusy(true, plan.Build.Count == 0 && !buildOnly ? "Starting" : "Building");

        var buildTime = Stopwatch.StartNew();
        if (!await _builder.BuildAsync(plan, step => ShowBuildStep(step, current)))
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

        return new PreparedGame(buildSeconds, planPaths, plan.Game);
    }

    // Shows what is building in the footer, and with a restart, in the game too. Called on any thread.
    private void ShowBuildStep(string step, RunningGame? current)
    {
        if (current is not null)
        {
            SetRestartStatus(current, $"{step}…");
        }

        Dispatcher.UIThread.Post(() =>
        {
            // The build may have ended or been stopped since.
            if (_busy && !_builder.StopRequested)
            {
                SetBusy(true, step);
            }
        });
    }

    private async Task<bool> SaveForRestartAsync(RunningGame current)
    {
        var save = current.ExpectSave();
        if (current.HasExited || !SetRestartStatus(current, "save"))
        {
            return false;
        }

        try
        {
            bool saved = await save.WaitAsync(TimeSpan.FromSeconds(15));
            if (!saved && !_builder.StopRequested)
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
    }

    // Whether game is the run that reports through statusFile, so a line from an older run doesn't act on a newer one.
    private static bool Reports(RunningGame? game, string statusFile) => game?.StatusFile == statusFile;

    private bool SetRestartStatus(RunningGame game, string status)
    {
        try
        {
            File.WriteAllText(game.StatusFile, status);
            return true;
        }
        catch (Exception exception) when (Failure.IsFile(exception))
        {
            _log.Add($"Couldn't report restart progress: {exception.Message}", LogKind.Warning);
            return false;
        }
    }

    // Deletes a file that is only housekeeping: nothing to clear, or nothing that can be, is fine.
    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception exception) when (Failure.IsFile(exception))
        {
        }
    }

    // Starts the game and stays with it until it exits.
    private async Task RunGameAsync(PreparedGame next, LaunchSettings settings, string? saveFolder, TaskCompletionSource<bool>? started)
    {
        bool watches = settings.Watches;
        var (command, embedded) = await EmbedAsync(next.Game);
        string statusFile = Path.Combine(_paths.GameFolder, "obj", $"restart-{Guid.NewGuid():N}.status");
        Directory.CreateDirectory(Path.GetDirectoryName(statusFile)!);
        saveFolder ??= next.Paths.SaveFolder(settings.Configuration);
        command = command with
        {
            Environment = new Dictionary<string, string?>(command.Environment)
            {
                [_paths.Restart.StatusVariable] = statusFile,
                [_paths.Restart.SavesVariable] = saveFolder,
                [TaskbarGroup.Variable] = TaskbarGroup.Id(_paths.Profile),
            },
        };
        _log.Add($"> {command}", LogKind.Step);
        int reportedError = 0;
        RunningProcess process;
        try
        {
            var clock = Stopwatch.StartNew();
            process = RunningProcess.Start(command, line =>
            {
                bool error = _log.AddOutput(line, watches ? $"[{clock.Elapsed.TotalSeconds,5:0.0}s] " : "") == LogKind.Error;
                if (error && watches)
                {
                    ShowWatchError(statusFile);
                }
                else if (error)
                {
                    Volatile.Write(ref reportedError, 1);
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

        var game = new RunningGame(process, statusFile, saveFolder, watches, next.Paths.RestartSlot);
        _game = game;
        _gameView.Start();
        SetBusy(false, watches ? "Hot reload running. Stop ends dotnet watch and the game." : "Game running");

        bool timedWindow = await TimeWindowAsync(game, embedded, next.BuildSeconds);
        // dotnet watch's game can't be waited for, so a hot reload start counts once watch runs.
        started?.TrySetResult(watches || timedWindow);

        int code = await process.WaitAsync();
        game.EndSave(false);
        TryDelete(statusFile);
        OnGameExited(game, code, timedWindow, reportedError: Volatile.Read(ref reportedError) != 0);
    }

    // Waits for the game's window and logs how long it took. False when none showed, or it can't be told: dotnet watch
    // starts the game as its own child, so only a direct run can be timed to its window.
    private async Task<bool> TimeWindowAsync(RunningGame game, bool embedded, double buildSeconds)
    {
        if (game.Watches || await game.Process.WaitForWindowAsync(TimeSpan.FromSeconds(60), WindowShown(embedded)) is not { } seconds)
        {
            return false;
        }

        _log.Add($"Window after {seconds:0.0} s (build {buildSeconds:0.0} s, total {buildSeconds + seconds:0.0} s)", LogKind.Success);
        return true;
    }

    // dotnet watch can stay alive after a build or its game has failed, so its errors show at once. Called on a pool thread.
    private void ShowWatchError(string statusFile) => Dispatcher.UIThread.InvokeAsync(() =>
    {
        if (!_busy && !_builder.StopRequested && Reports(_game, statusFile))
        {
            ShowGameError();
        }
    });

    // Logs how the game ended and, if it is still the launcher's game, shows the launcher idle or failed.
    private void OnGameExited(RunningGame game, int code, bool timedWindow, bool reportedError)
    {
        bool watches = game.Watches;
        bool openedWindow = timedWindow || (_game == game && game.WindowShown);
        bool failed = GameExit.Failed(code, watches, openedWindow, reportedError);
        string exitMessage = $"{(watches ? "dotnet watch" : "Game")} exited with code {code}";
        _log.Add(exitMessage, failed ? LogKind.Error : LogKind.Step);
        if (_game == game)
        {
            _game = null;
            bool showFailure = failed && !_busy && !_builder.StopRequested;
            SetBusy(_busy, _busy ? StatusText.Text ?? "" : failed ? exitMessage : "Ready", failed: showFailure);
            if (showFailure)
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
                    _restartingGame!.EndSave(saved);
                }
            });
        }
    }

    private async void Stop() => await StopAsync();

    // The footer's Build button: Stop while a build or start is under way.
    private void BuildOrStop()
    {
        if (_busy)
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
        _builder.RequestStop();
        bool cancelRestart = _restartingGame is not null;
        _restartingGame?.EndSave(false);
        await _builder.KillStepAsync();

        if (!cancelRestart)
        {
            await StopGameAsync();
        }
    }

    private async Task StopGameAsync()
    {
        var game = _game;
        bool recording = _recording.Video is not null;
        _game = null;
        SetCanStop(_busy);
        if (game is not null)
        {
            // The view clears at once; the kill can take a moment.
            GameHost.IsVisible = false;
            RestoreLauncherFocus();
            if (recording)
            {
                await _recording.VideoSavedAsync(game.Process);
            }

            await Task.Run(game.Process.Kill);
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
        PlayButton.IsEnabled = BuildExeButton.IsEnabled = RunExeButton.IsEnabled = !busy;
        ShowGameSpinner();
        SetCanStop(Playing);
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
