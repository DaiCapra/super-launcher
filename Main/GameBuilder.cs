using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Super.Launcher;

// The parts of a run that need no window: planning, running the build's steps, copying the build to a run folder and
// choosing a free slot. It is told when Stop was pressed and kills the step that runs then; every method stops there.
internal sealed class GameBuilder(RepoPaths paths, LauncherLog log)
{
    private RunningProcess? _step;

    public bool StopRequested { get; private set; }

    // A new run: Stop was for the one before.
    public void Reset() => StopRequested = false;

    public void RequestStop() => StopRequested = true;

    // The status a run ends on: Stopped if Stop was pressed, else status.
    public string StatusUnlessStopped(string status) => StopRequested ? "Stopped" : status;

    // Kills the running step, which can take a moment.
    public Task KillStepAsync()
    {
        var step = _step;
        return step is null ? Task.CompletedTask : Task.Run(step.Kill);
    }

    public void KillStep() => _step?.Kill();

    // The usual slot, or the restart slot while a game runs from the usual one and holds its DLLs, as hot reload's does.
    public async Task<RepoPaths> FreeSlotAsync(string configuration)
    {
        string usualFolder = (paths with { RestartSlot = false }).OutputFolder(configuration);
        if (!await Task.Run(() => RunningProcess.RunsFrom(paths.ExeFile, usualFolder)))
        {
            return paths with { RestartSlot = false };
        }

        log.Add("A game runs from the usual build, so this one builds in the restart slot", LogKind.Step);
        return paths with { RestartSlot = true };
    }

    // The plan for slot. A restart that may reuse the running game's slot does, when that slot needs no build.
    public Task<(LaunchPlan Plan, RepoPaths Paths)> PlanAsync(LaunchSettings settings, RepoPaths slot, RunningGame? current)
    {
        string configuration = settings.Configuration;
        bool mayReuseCurrent = current is { Watches: false } && !settings.Watches && !settings.ForceFullBuild;
        bool currentSlot = current?.InRestartSlot ?? false;
        return Task.Run(async () =>
        {
            // The stamp runs git, and the plan below reads every source file, so they run side by side. Awaited rather
            // than read with .Result, so a failure reaches the caller as itself.
            var stampTask = Task.Run(() => BuildStamp.Compute(slot));
            var sources = Task.Run(() => LaunchPlan.Sources(slot, configuration));
            string stamp = await stampTask;
            if (mayReuseCurrent)
            {
                var active = slot with { RestartSlot = currentSlot };
                var reuse = CreatePlan(active, active == slot ? await sources : LaunchPlan.Sources(active, configuration));
                if (reuse.Build.Count == 0)
                {
                    return (reuse, active);
                }
            }

            return (CreatePlan(slot, await sources), slot);

            LaunchPlan CreatePlan(RepoPaths planSlot, SourceState slotSources) => LaunchPlan.Create(settings, planSlot, new LaunchState(
                stamp,
                BuildStamp.Read(planSlot.BuildStampFile(configuration)),
                BuildStamp.Read(planSlot.RestoreStampFile),
                planSlot.MissingContent(configuration),
                slotSources), restarting: current is not null);
        });
    }

    // Runs the plan's build, then its full build if the fast one failed. showStep gets each step and project, on any thread.
    public async Task<bool> BuildAsync(LaunchPlan plan, Action<string>? showStep)
    {
        bool built = await RunStepsAsync(plan.Build, plan, showStep);
        if (!built && !StopRequested && plan.Fallback.Count > 0)
        {
            log.Add("Fast build failed, trying a full build", LogKind.Warning);
            built = await RunStepsAsync(plan.Fallback, plan, showStep);
        }
        return built;
    }

    // Runs the steps in order. False when one fails or Stop was pressed.
    public async Task<bool> RunStepsAsync(IReadOnlyList<Command> steps, LaunchPlan? plan, Action<string>? showStep = null)
    {
        foreach (var step in steps)
        {
            if (StopRequested)
            {
                return false;
            }

            showStep?.Invoke(step.Label);
            if (!await RunStepAsync(step, plan, showStep))
            {
                return false;
            }
        }

        return true;
    }

    // Starts command as the step that Stop kills, and waits for its exit code. Null when it ran past limit and was killed.
    public async Task<int?> RunAsync(Command command, Action<string> onLine, TimeSpan? limit = null)
    {
        log.Add($"{command.Label}: {command}", LogKind.Step);
        var running = RunningProcess.Start(command, onLine);
        _step = running;
        try
        {
            return await running.WaitAsync().WaitAsync(limit ?? Timeout.InfiniteTimeSpan);
        }
        catch (TimeoutException)
        {
            running.Kill();
            return null;
        }
        finally
        {
            _step = null;
        }
    }

    private async Task<bool> RunStepAsync(Command step, LaunchPlan? plan, Action<string>? showStep)
    {
        var time = Stopwatch.StartNew();
        Stopwatch? projectTime = null;
        int? code;
        try
        {
            foreach (var (file, text) in step.Files ?? new Dictionary<string, string>())
            {
                TextFile.Write(file, text);
            }

            // A quiet step still shows warnings, such as MSBuild retrying a copy onto a locked DLL.
            code = await RunAsync(step, line =>
            {
                if (BuildProgress.Started(line) is { } started)
                {
                    LogProjectTime();
                    projectTime = Stopwatch.StartNew();
                    log.Add($"  [{started.Number}/{started.Count}] {started.Name}", LogKind.Step);
                    showStep?.Invoke($"Building {started.Name} ({started.Number} of {started.Count})");
                    return;
                }

                if (!step.Quiet && BuildProgress.Finished(line) is { } finished)
                {
                    log.Add($"  Built {finished}", LogKind.Step);
                    showStep?.Invoke($"{step.Label}: built {finished}");
                    return;
                }

                if (!step.Quiet || LogLine.Classify(line) == LogKind.Warning)
                {
                    log.AddOutput(line);
                }
            });
        }
        catch (Exception exception) when (Failure.IsRun(exception))
        {
            log.Add($"Couldn't start {step.FileName}: {exception.Message}", LogKind.Error);
            return false;
        }

        if (StopRequested)
        {
            log.Add("Stopped", LogKind.Warning);
            return false;
        }

        if (projectTime is not null)
        {
            LogProjectTime();
        }
        else
        {
            log.Add($"  {time.Elapsed.TotalSeconds:0.0} s", LogKind.Step);
        }

        if (code != 0)
        {
            log.Add($"{step.Label} failed with code {code}", step.Quiet ? LogKind.Warning : LogKind.Error);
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

        return true;

        void LogProjectTime()
        {
            if (projectTime is not null)
            {
                log.Add($"        {projectTime.Elapsed.TotalSeconds:0.0} s", LogKind.Step);
            }
        }
    }

    // Copies the build in slot to a run folder no game is using. Returns the command that starts the game there.
    public static Task<Command> CopyForRunAsync(Command game, RepoPaths slot, string configuration) => Task.Run(() =>
    {
        string exe = Path.GetFileName(game.FileName);
        for (int copy = 0; copy < 2; copy++)
        {
            string folder = slot.RunFolder(configuration, copy);
            if (!RunningProcess.RunsFrom(exe, folder))
            {
                RunCopy.Update(slot.OutputFolder(configuration), folder);
                return game with { FileName = Path.Combine(folder, exe) };
            }
        }

        throw new IOException("Games are running from both run folders. Close one and try again.");
    });
}
