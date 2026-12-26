using System.Diagnostics;
using System.IO;
using System.Text;

namespace Super.Launcher;

// A started command, its output sent line by line to onLine (on a pool thread).
public sealed class RunningProcess
{
    private readonly Process _process;

    private RunningProcess(Process process, Command command)
    {
        _process = process;
        Command = command;
    }

    public Command Command { get; }
    public bool HasExited => _process.HasExited;

    public static RunningProcess Start(Command command, Action<string> onLine)
    {
        var start = new ProcessStartInfo(command.FileName, command.Arguments)
        {
            WorkingDirectory = command.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var (key, value) in command.Environment)
        {
            start.Environment[key] = value;
        }

        var process = new Process { StartInfo = start };
        DataReceivedEventHandler send = (_, e) =>
        {
            if (e.Data is { } line)
            {
                onLine(line);
            }
        };
        process.OutputDataReceived += send;
        process.ErrorDataReceived += send;
        process.Start();
        if (command.Raised)
        {
            Raise(process);
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return new RunningProcess(process, command);
    }

    // Linux and macOS let only root raise a priority, and the process may have ended already. It runs as it is then.
    private static void Raise(Process process)
    {
        try
        {
            process.PriorityClass = ProcessPriorityClass.AboveNormal;
        }
        catch (Exception exception) when (Failure.IsProcess(exception) || exception is NotSupportedException)
        {
        }
    }

    public async Task<int> WaitAsync()
    {
        await _process.WaitForExitAsync();
        return _process.ExitCode;
    }

    // dotnet watch and the game start their own children (the game, the cook), so the whole tree goes. Waits for the
    // process to be gone, so a build that follows doesn't find the game's DLLs still locked and retry its copies.
    public void Kill()
    {
        try
        {
            if (!_process.HasExited)
            {
                KillTree(_process);
            }
        }
        catch (Exception exception) when (IsKillFailure(exception))
        {
        }
    }

    private static void KillTree(Process process)
    {
        process.Kill(entireProcessTree: true);
        process.WaitForExit(5000);
    }

    // What Process.Kill throws for a process that's already gone, can't be opened, or whose tree only partly ended.
    private static bool IsKillFailure(Exception exception) =>
        Failure.IsProcess(exception) || exception is AggregateException;

    // Stops game processes started from folder (and their children) that no running launcher holds, such as one left
    // from an earlier launcher. A game another open launcher started is left running. Returns their ids.
    public static List<int> KillStrays(string exeName, string folder)
    {
        var killed = new List<int>();
        foreach (var process in ProcessesFrom(exeName, folder))
        {
            try
            {
                if (!HasLauncher(process))
                {
                    KillTree(process);
                    killed.Add(process.Id);
                }
            }
            catch (Exception exception) when (IsKillFailure(exception))
            {
            }
        }

        return killed;
    }

    // Whether a game process of exeName runs from folder.
    public static bool RunsFrom(string exeName, string folder) => ProcessesFrom(exeName, folder).Any();

    // The processes of exeName that run from folder. Each is disposed when the caller moves on to the next.
    private static IEnumerable<Process> ProcessesFrom(string exeName, string folder)
    {
        foreach (var process in Process.GetProcessesByName(ProcessName(exeName)))
        {
            using (process)
            {
                if (ExePath(process) is { } path && path.StartsWith(folder, Platform.PathComparison))
                {
                    yield return process;
                }
            }
        }
    }

    // Null for a process that's already gone or can't be opened.
    private static string? ExePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception exception) when (IsKillFailure(exception))
        {
            return null;
        }
    }

    // What Process calls the exe: its file name without the suffix. Only that suffix goes, so a Linux game called
    // Trains.Super keeps its name.
    private static string ProcessName(string exeName) => Platform.ExecutableSuffix.Length > 0
        && exeName.EndsWith(Platform.ExecutableSuffix, StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileName(exeName)[..^Platform.ExecutableSuffix.Length]
            : Path.GetFileName(exeName);

    // Whether a running launcher started process, directly or through dotnet watch. A parent counts only if it started
    // before its child, so a reused id of a launcher that's gone doesn't.
    private static bool HasLauncher(Process process)
    {
        string launcher = Process.GetCurrentProcess().ProcessName;
        int? parentId = Platform.ParentId(process);
        DateTime started = process.StartTime;
        for (int depth = 0; depth < 4 && parentId is { } id; depth++)
        {
            try
            {
                using var parent = Process.GetProcessById(id);
                if (parent.StartTime > started)
                {
                    return false;
                }

                if (parent.ProcessName.Equals(launcher, StringComparison.OrdinalIgnoreCase))
                {
                    return !parent.HasExited;
                }

                started = parent.StartTime;
                parentId = Platform.ParentId(parent);
            }
            catch (Exception exception) when (exception is ArgumentException || IsKillFailure(exception))
            {
                return false;
            }
        }

        return false;
    }

    // Seconds until the process shows a window, or null if it exits or takes longer than the limit. A game inside the
    // launcher has no top-level window for Process to find, so the launcher says when it's shown.
    public async Task<double?> WaitForWindowAsync(TimeSpan limit, Func<bool>? shownInLauncher = null)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < limit)
        {
            if (_process.HasExited)
            {
                return null;
            }

            if (shownInLauncher is not null ? shownInLauncher() : HasMainWindow())
            {
                return watch.Elapsed.TotalSeconds;
            }

            await Task.Delay(50);
        }

        return null;
    }

    private bool HasMainWindow()
    {
        _process.Refresh();
        return _process.MainWindowHandle != IntPtr.Zero;
    }
}
