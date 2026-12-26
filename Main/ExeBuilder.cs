using System.Diagnostics;
using System.IO;

namespace Super.Launcher;

// Build exe: publishes the game and smoke tests it. The steps run through builder, so Stop ends them too.
internal sealed class ExeBuilder(RepoPaths paths, LauncherLog log, GameBuilder builder)
{
    public const string Built = "Exe built";

    // Returns the status to end on. showStatus gets each part's own as it starts.
    public async Task<string> BuildAsync(Action<string> showStatus)
    {
        var plan = PublishPlan.Create(paths);
        try
        {
            if (Directory.Exists(paths.PublishFolder))
            {
                Directory.Delete(paths.PublishFolder, recursive: true);
            }
        }
        catch (Exception exception) when (Failure.IsFile(exception))
        {
            log.Add($"Couldn't clear {paths.PublishFolder}. Is the published game running? {exception.Message}", LogKind.Error);
            return "Build exe failed";
        }

        var time = Stopwatch.StartNew();
        if (!await builder.RunStepsAsync([plan.Publish], null))
        {
            return builder.StatusUnlessStopped("Build exe failed");
        }

        log.Add($"Published in {time.Elapsed.TotalSeconds:0.0} s", LogKind.Success);

        showStatus("Smoke test");
        if (!await SmokeTestAsync(plan.SmokeTest))
        {
            return builder.StatusUnlessStopped("Smoke test failed");
        }

        log.Add($"Built {paths.PublishFolder} in {time.Elapsed.TotalSeconds:0.0} s", LogKind.Success);
        return Built;
    }

    // One hidden frame from the published exe. It must exit 0 within two minutes.
    private async Task<bool> SmokeTestAsync(Command command)
    {
        int? code = await builder.RunAsync(command, line => log.AddOutput(line), TimeSpan.FromMinutes(2));
        if (code is null)
        {
            log.Add("Smoke test took over two minutes", LogKind.Error);
            return false;
        }

        if (builder.StopRequested)
        {
            return false;
        }

        if (code != 0)
        {
            log.Add($"Smoke test failed with code {code}", LogKind.Error);
            return false;
        }

        log.Add("Smoke test passed", LogKind.Success);
        return true;
    }
}
