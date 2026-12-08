using System.Diagnostics;
using System.IO;
using System.Text;

namespace Super.Launcher;

// A started command, its output sent line by line to onLine (on a pool thread).
public sealed class RunningProcess
{
    private readonly Process _process;

    private RunningProcess(Process process)
    {
        _process = process;
    }

    public Command Command { get; private init; } = null!;
    public bool HasExited => _process.HasExited;

    public static RunningProcess Start(Command command, Action<string> onLine)
    {
        var start = new ProcessStartInfo(command.FileName)
        {
            WorkingDirectory = command.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in command.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (key, value) in command.Environment)
        {
            start.Environment[key] = value;
        }

        var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => Send(e.Data);
        process.ErrorDataReceived += (_, e) => Send(e.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return new RunningProcess(process) { Command = command };

        void Send(string? line)
        {
            if (line is not null)
            {
                onLine(line);
            }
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
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(5000);
            }
        }
        catch (Exception exception) when (IsKillFailure(exception))
        {
        }
    }

    // What Process.Kill throws for a process that's already gone, can't be opened, or whose tree only partly ended.
    private static bool IsKillFailure(Exception exception) =>
        exception is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException;

    // Stops game processes started from folder (and their children) that the launcher didn't start, such as one left
    // from an earlier launcher. Returns their ids.
    public static List<int> KillStrays(string exeName, string folder)
    {
        var killed = new List<int>();
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exeName)))
        {
            using (process)
            {
                try
                {
                    string? path = process.MainModule?.FileName;
                    if (path is null || !path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                    killed.Add(process.Id);
                }
                catch (Exception exception) when (IsKillFailure(exception))
                {
                }
            }
        }

        return killed;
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
