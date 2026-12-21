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
        if (!await Task.Run(() => RunningProcess.RunsFrom(paths.Profile.ResolvedExeName + Platform.ExecutableSuffix, usualFolder)))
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

    // Runs the plan's build, then its full build if the fast one failed. A restart shows each step in the game.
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
            log.Add($"{step.Label}: {step}", LogKind.Step);
            RunningProcess running;
            try
            {
                // A quiet step still shows warnings, such as MSBuild retrying a copy onto a locked DLL.
                running = RunningProcess.Start(step, line =>
                {
                    if (!step.Quiet || LogLine.Classify(line) == LogKind.Warning)
                    {
                        log.AddOutput(line);
                    }
                });
            }
            catch (Win32Exception exception)
            {
                log.Add($"Couldn't start {step.FileName}: {exception.Message}", LogKind.Error);
                return false;
            }

            _step = running;
            var time = Stopwatch.StartNew();
            int code = await running.WaitAsync();
            _step = null;
            if (StopRequested)
            {
                log.Add("Stopped", LogKind.Warning);
                return false;
            }

            log.Add($"  {time.Elapsed.TotalSeconds:0.0} s", LogKind.Step);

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
        }

        return true;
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

    // One hidden frame from the published exe. It must exit 0 within two minutes.
    public async Task<bool> SmokeTestAsync(Command command)
    {
        log.Add($"{command.Label}: {command}", LogKind.Step);
        var running = RunningProcess.Start(command, line => log.AddOutput(line));
        _step = running;
        var wait = running.WaitAsync();
        bool finished = await Task.WhenAny(wait, Task.Delay(TimeSpan.FromMinutes(2))) == wait;
        _step = null;
        if (!finished)
        {
            running.Kill();
            log.Add("Smoke test took over two minutes", LogKind.Error);
            return false;
        }

        if (StopRequested)
        {
            return false;
        }

        if (wait.Result != 0)
        {
            log.Add($"Smoke test failed with code {wait.Result}", LogKind.Error);
            return false;
        }

        log.Add("Smoke test passed", LogKind.Success);
        return true;
    }
}
