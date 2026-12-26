using System.Text.Json;
using Avalonia.Threading;

namespace Super.Launcher;

// Listing and recording with the game's script, and what the page shows of it.
internal sealed partial class RecordingsView
{
    // The task of the list being read, for tests that wait for it.
    internal Task Listing { get; private set; } = Task.CompletedTask;

    // The task of the recording being made, for tests that wait for it.
    internal Task Recording { get; private set; } = Task.CompletedTask;

    private void Reload(bool build = false) => Listing = ReloadAsync(build);

    // Asks the script for the list, off the UI thread, and shows it when it comes. A newer ask wins.
    private async Task ReloadAsync(bool build)
    {
        if (_script is not { } script)
        {
            return;
        }

        int version = ++_listVersion;
        _activity.Text = build ? "Building the game and reading the list..." : "Reading the list...";
        _listing = true;
        UpdateBusy();
        try
        {
            var (entries, error) = await script.ListAsync(build);
            if (version != _listVersion)
            {
                return;
            }

            if (entries is null)
            {
                _summary.Text = "The list failed: see the log";
                Append($"The list failed {error}", LogKind.Error);
                return;
            }

            _entries = entries;
            BuildTree();
        }
        catch (Exception e) when (Failure.IsProcess(e) || e is JsonException or IOException)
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
    private void Watch(string results)
    {
        _watch?.Dispose();
        _watch = null;
        try
        {
            _watch = new SettledFileWatch(results, () => Reload());
        }
        catch (Exception e) when (Failure.IsFile(e) || e is ArgumentException)
        {
            Append($"Not watching {_profile!.Results}: {e.Message}", LogKind.Warning);
        }
    }

    private void Record(IReadOnlyList<string> ids) => Recording = RecordAsync(ids);

    private async Task RecordAsync(IReadOnlyList<string> ids)
    {
        if (_script is not { IsIdle: true } script)
        {
            return;
        }

        // What this run will make: the script rewrites those videos, so the player must not hold them.
        script.Prepare(ids.Count == 0 ? _entries.Select(entry => entry.Id) : ids);
        ShowDetails();
        await _video.UnloadAsync();
        try
        {
            script.Record(ids);
        }
        catch (Exception e) when (Failure.IsProcess(e))
        {
            Append($"Recording didn't start: {e.Message}", LogKind.Error);
            ShowDetails();
            return;
        }

        _logPanel.Log.Restart();
        Append($"> {script.Name} {(ids.Count == 0 ? "(all)" : string.Join(' ', ids))}", LogKind.Step);
        _activity.Text = "Starting...";
        BuildTree();
        try
        {
            int exitCode = await script.WaitAsync();
            Append(exitCode == 0 ? "Done." : $"Finished with exit code {exitCode}.", exitCode == 0 ? LogKind.Success : LogKind.Error);
        }
        finally
        {
            BuildTree();
            Reload();
        }
    }

    private void Cancel()
    {
        if (_script?.Cancel() == true)
        {
            Append("Cancelled.", LogKind.Warning);
        }
    }

    // A line a run printed, into the log. It also shows beside the tabs, so a run says what it's doing (building, which
    // recording) without the log in view, and the tree shows which recording is turning and which still wait.
    private void OnOutput(string text) => Dispatcher.UIThread.Post(() =>
    {
        _logPanel.Log.AddOutput(text);
        if (IsRecording && text.Trim() is { Length: > 0 } shown)
        {
            _activity.Text = shown;
            if (_script!.Follow(shown))
            {
                BuildTree();
            }
        }
    });
}
