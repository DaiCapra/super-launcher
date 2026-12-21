using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Threading;

namespace Super.Launcher;

// The game's script: the list, recording, cancelling and watching what it writes.
internal sealed partial class RecordingsView
{
    private string ScriptPath => Path.Combine(_paths!.Root, _profile!.Script);

    private ProcessStartInfo Start(IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = _paths!.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-File", ScriptPath }.Concat(arguments))
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    // The task of the list being read, for tests that wait for it.
    internal Task Listing { get; private set; } = Task.CompletedTask;

    // The task of the recording being made, for tests that wait for it.
    internal Task Recording { get; private set; } = Task.CompletedTask;

    private void Reload(bool build = false) => Listing = ReloadAsync(build);

    // Asks the script for the list, off the UI thread, and shows it when it comes. A newer ask wins. The script lists from
    // the game's last build; with build it builds first, which can take a minute.
    private async Task ReloadAsync(bool build)
    {
        if (_paths is null)
        {
            return;
        }

        int version = ++_listVersion;
        _activity.Text = build ? "Building the game and reading the list..." : "Reading the list...";
        _listing = true;
        UpdateBusy();
        try
        {
            using var process = Process.Start(Start(build ? ["-List", "-Json", "-Build"] : ["-List", "-Json"]))
                ?? throw new InvalidOperationException("pwsh didn't start.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            string text = await output;
            string errors = await error;
            if (version != _listVersion)
            {
                return;
            }

            if (process.ExitCode != 0)
            {
                _summary.Text = "The list failed: see the log";
                Append($"The list failed (exit {process.ExitCode}): {errors.Trim()}", LogKind.Error);
                return;
            }

            _entries = RecordingEntry.ParseList(text);
            BuildTree();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or System.Text.Json.JsonException or IOException)
        {
            if (version == _listVersion)
            {
                _summary.Text = "The list couldn't be read: see the log";
                Append($"The list couldn't be read: {e.Message}", LogKind.Error);
            }
        }
        finally
        {
            if (version == _listVersion)
            {
                _listing = false;
                UpdateBusy();
            }
        }
    }

    // Watches the results file: a recording finishing, here or elsewhere, refreshes the list once things settle.
    private void Watch(RepoPaths paths, RecordingsProfile profile)
    {
        string file = Path.GetFullPath(Path.Combine(paths.Root, profile.Results));
        string folder = Path.GetDirectoryName(file)!;
        try
        {
            Directory.CreateDirectory(folder);
            var watcher = new FileSystemWatcher(folder, Path.GetFileName(file))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };
            void Changed(object? sender, EventArgs e) => Dispatcher.UIThread.Post(() =>
            {
                _reload.Stop();
                _reload.Start();
            });
            watcher.Changed += Changed;
            watcher.Created += Changed;
            watcher.Renamed += Changed;
            _watcher = watcher;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            Append($"Not watching {profile.Results}: {e.Message}", LogKind.Warning);
        }
    }

    private void Record(IReadOnlyList<string> ids) => Recording = RecordAsync(ids);

    private async Task RecordAsync(IReadOnlyList<string> ids)
    {
        if (_running is not null || _starting || _paths is null)
        {
            return;
        }

        // What this run will make: the script rewrites those videos, so the player must not hold them.
        _queued.Clear();
        foreach (var id in ids.Count == 0 ? _entries.Select(entry => entry.Id) : ids.AsEnumerable())
        {
            _queued.Add(id);
        }

        _recordingIds.Clear();
        _starting = true;
        ShowDetails();
        await StopVideoAsync();
        Process process;
        try
        {
            process = Process.Start(Start(ids)) ?? throw new InvalidOperationException("pwsh didn't start.");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _queued.Clear();
            _starting = false;
            Append($"Recording didn't start: {e.Message}", LogKind.Error);
            ShowDetails();
            return;
        }

        _running = process;
        _starting = false;
        _logPanel.Log.Restart();
        Append($"> {Path.GetFileName(ScriptPath)} {(ids.Count == 0 ? "(all)" : string.Join(' ', ids))}", LogKind.Step);
        _activity.Text = "Starting...";
        UpdateBusy();
        BuildTree();
        process.OutputDataReceived += (_, e) => Line(e.Data, status: true);
        process.ErrorDataReceived += (_, e) => Line(e.Data, status: true);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        ShowDetails();
        try
        {
            await process.WaitForExitAsync();
            Append(process.ExitCode == 0 ? "Done." : $"Finished with exit code {process.ExitCode}.", process.ExitCode == 0 ? LogKind.Success : LogKind.Error);
        }
        finally
        {
            _running = null;
            _queued.Clear();
            _recordingIds.Clear();
            process.Dispose();
            UpdateBusy();
            BuildTree();
            Reload();
        }
    }

    // Stops the script and everything it started: the game it runs, and ffmpeg.
    private void Cancel()
    {
        if (_running is { } process)
        {
            try
            {
                process.Kill(entireProcessTree: true);
                Append("Cancelled.", LogKind.Warning);
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // It had already ended.
            }
        }
    }

    // A line of the script's output, into the log. With status, it also shows beside the buttons, so a run says what it's
    // doing (building, which recording) without the log in view.
    private void Line(string? text, bool status = false)
    {
        if (text is null)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            _logPanel.Log.AddOutput(text);
            if (status && _running is not null && text.Trim() is { Length: > 0 } shown)
            {
                _activity.Text = shown;
                Progress(shown);
            }
        });
    }

    // The script prints "Recording 2/5: id (...)" as it starts one and "id: passed, ..." or "id: failed ..." as it ends:
    // the tree shows which is turning and which still wait.
    private void Progress(string line)
    {
        var started = Regex.Match(line, @"^Recording \d+/\d+: (\S+)");
        var ended = Regex.Match(line, @"^(\S+): (passed|failed)\b");
        if (started.Success)
        {
            _recordingIds.Add(started.Groups[1].Value);
        }
        else if (ended.Success && _queued.Remove(ended.Groups[1].Value))
        {
            _recordingIds.Remove(ended.Groups[1].Value);
        }
        else
        {
            return;
        }

        BuildTree();
    }
}
