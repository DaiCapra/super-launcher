using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Super.Launcher;

// Where a recording is in the run that is going on.
internal enum RecordingStage
{
    None,
    Waiting,
    Recording,
}

// The game's script, run with pwsh: it lists the recordings, and makes them one run at a time. Everything but Output
// belongs to the UI thread.
internal sealed class RecordingsScript(RepoPaths paths, RecordingsProfile profile)
{
    // What the run will still make, and which of those it has begun.
    private readonly HashSet<string> _queued = [];
    private readonly HashSet<string> _begun = [];
    private readonly string _path = Path.Combine(paths.Root, profile.Script);
    private bool _preparing;
    private Process? _running;

    // A line a run printed. Raised on a pool thread.
    public event Action<string>? Output;

    public string Name => Path.GetFileName(_path);

    public bool IsRunning => _running is not null;

    // Whether a run can begin: none is going on or being prepared.
    public bool IsIdle => !IsRunning && !_preparing;

    // The recordings as the script lists them from the game's last build; with build it builds first, which can take a
    // minute. Entries is null when the script fails, and Error then says why.
    public async Task<(IReadOnlyList<RecordingEntry>? Entries, string Error)> ListAsync(bool build)
    {
        using var process = Start(build ? ["-List", "-Json", "-Build"] : ["-List", "-Json"]);
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        string text = await output;
        string errors = await error;
        return process.ExitCode == 0
            ? (RecordingEntry.ParseList(text), "")
            : (null, $"(exit {process.ExitCode}): {errors.Trim()}");
    }

    // Takes the next run for these ids, so no other can begin while the page gets ready for it. Record follows.
    public void Prepare(IEnumerable<string> ids)
    {
        _queued.UnionWith(ids);
        _preparing = true;
    }

    // Starts making the recordings; no ids makes all of them. Throws when pwsh doesn't start, and the run is off.
    public void Record(IReadOnlyList<string> ids)
    {
        _preparing = false;
        try
        {
            _running = Start(ids);
        }
        catch
        {
            _queued.Clear();
            throw;
        }

        _running.OutputDataReceived += OnOutput;
        _running.ErrorDataReceived += OnOutput;
        _running.BeginOutputReadLine();
        _running.BeginErrorReadLine();
    }

    // Completes with the exit code when the run that Record started has ended.
    public async Task<int> WaitAsync()
    {
        using var process = _running!;
        try
        {
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        finally
        {
            _running = null;
            _queued.Clear();
            _begun.Clear();
        }
    }

    // Stops the run and everything it started: the game it runs, and ffmpeg. False when there was none to stop.
    public bool Cancel()
    {
        try
        {
            _running?.Kill(entireProcessTree: true);
            return IsRunning;
        }
        catch (Exception e) when (Failure.IsProcess(e))
        {
            // It had already ended.
            return false;
        }
    }

    public RecordingStage StageOf(string id) =>
        !IsRunning ? RecordingStage.None
        : _begun.Contains(id) ? RecordingStage.Recording
        : _queued.Contains(id) ? RecordingStage.Waiting
        : RecordingStage.None;

    // The script prints "Recording 2/5: id (...)" as it starts one and "id: passed, ..." or "id: failed ..." as it ends.
    // Returns whether the line changed a recording's stage.
    public bool Follow(string line)
    {
        var started = Regex.Match(line, @"^Recording \d+/\d+: (\S+)");
        if (started.Success)
        {
            _begun.Add(started.Groups[1].Value);
            return true;
        }

        var ended = Regex.Match(line, @"^(\S+): (passed|failed)\b");
        if (ended.Success && _queued.Remove(ended.Groups[1].Value))
        {
            _begun.Remove(ended.Groups[1].Value);
            return true;
        }

        return false;
    }

    private void OnOutput(object sender, DataReceivedEventArgs e)
    {
        if (e.Data is { } line)
        {
            Output?.Invoke(line);
        }
    }

    private Process Start(IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = paths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-File", _path }.Concat(arguments))
        {
            info.ArgumentList.Add(argument);
        }

        return Process.Start(info) ?? throw new InvalidOperationException("pwsh didn't start.");
    }
}
