using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Super.Launcher;

// Build exe, with its smoke test and zip, and the footer's other buttons.
public partial class MainWindow
{
    private async void BuildExe()
    {
        if (_busy)
        {
            return;
        }

        _stopRequested = false;
        SetBusy(true, "Publishing");
        _log.Add("");
        _log.Add("Build exe", LogKind.Step);

        string status;
        try
        {
            status = await BuildExeAsync();
        }
        catch (Exception exception) when (IsRunError(exception))
        {
            _log.Add($"Couldn't build the exe: {exception.Message}", LogKind.Error);
            status = "Build exe failed";
        }

        SetBusy(false, status, failed: status is not ("Exe built" or "Stopped"));
    }

    // Publishes, smoke tests and zips. Returns the status to end on.
    private async Task<string> BuildExeAsync()
    {
        var plan = PublishPlan.Create(_paths, DateTime.Now, await CommitNameAsync());
        try
        {
            if (Directory.Exists(_paths.PublishFolder))
            {
                Directory.Delete(_paths.PublishFolder, recursive: true);
            }
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            _log.Add($"Couldn't clear {_paths.PublishFolder}. Is the published game running? {exception.Message}", LogKind.Error);
            return "Build exe failed";
        }

        var time = Stopwatch.StartNew();
        if (!await RunStepsAsync([plan.Publish], null))
        {
            return StatusUnlessStopped("Build exe failed");
        }

        _log.Add($"Published in {time.Elapsed.TotalSeconds:0.0} s", LogKind.Success);

        SetBusy(true, "Smoke test");
        if (!await SmokeTestAsync(plan.SmokeTest))
        {
            return StatusUnlessStopped("Smoke test failed");
        }

        SetBusy(true, "Zipping");
        await Task.Run(() =>
        {
            File.Delete(plan.ZipPath);
            ZipFile.CreateFromDirectory(_paths.PublishFolder, plan.ZipPath, CompressionLevel.Optimal, includeBaseDirectory: true);
        });
        double megabytes = new FileInfo(plan.ZipPath).Length / (1024.0 * 1024.0);
        _log.Add($"Built {plan.ZipPath} ({megabytes:0} MB) in {time.Elapsed.TotalSeconds:0.0} s", LogKind.Success);
        return "Exe built";
    }

    // The commit the build is from, marked dirty when there are uncommitted changes.
    private Task<string> CommitNameAsync() => Task.Run(() =>
    {
        string hash = BuildStamp.Git(_paths.Root, "rev-parse", "--short", "HEAD").Trim();
        bool dirty = BuildStamp.Git(_paths.Root, "status", "--porcelain").Trim().Length > 0;
        return (hash == "" ? "nogit" : hash) + (dirty ? "-dirty" : "");
    });

    // One hidden frame from the published exe. It must exit 0 within two minutes.
    private async Task<bool> SmokeTestAsync(Command command)
    {
        _log.Add($"{command.Label}: {command}", LogKind.Step);
        var running = RunningProcess.Start(command, line => _log.AddOutput(line));
        _step = running;
        var wait = running.WaitAsync();
        bool finished = await Task.WhenAny(wait, Task.Delay(TimeSpan.FromMinutes(2))) == wait;
        _step = null;
        if (!finished)
        {
            running.Kill();
            _log.Add("Smoke test took over two minutes", LogKind.Error);
            return false;
        }

        if (_stopRequested)
        {
            return false;
        }

        if (wait.Result != 0)
        {
            _log.Add($"Smoke test failed with code {wait.Result}", LogKind.Error);
            return false;
        }

        _log.Add("Smoke test passed", LogKind.Success);
        return true;
    }



    // The published exe, started on its own: it outlives the launcher and its output isn't logged, as for a player.
    private void RunExe()
    {
        string exe = _paths.PublishedExe;
        if (!File.Exists(exe))
        {
            _log.Add($"There's no {exe} yet. Build exe makes it.", LogKind.Error);
            return;
        }

        _log.Add($"Run exe: {exe}", LogKind.Step);
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = _paths.PublishFolder });
    }

    private static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Platform.OpenFolder(folder);
    }
}
