using Avalonia.Threading;
using static Super.Launcher.Native;

namespace Super.Launcher;

// Commands for --background, read a line at a time from standard input and run on the window's thread. A test drives
// the launcher this way rather than with UI Automation, which lets the launcher take the foreground.
internal static class StandardInputCommands
{
    public static void Listen(Dispatcher dispatcher, IReadOnlyDictionary<string, Action> commands, Action<string> unknown)
    {
        // The children (git, the build, the game) mustn't inherit the pipe: while this reads it, anything else touching
        // the same pipe waits, so git hung on its first look at its standard input.
        if (OperatingSystem.IsWindows())
        {
            SetHandleInformation(GetStdHandle(StdInputHandle), HandleFlagInherit, 0);
        }

        var thread = new Thread(() =>
        {
            while (Console.In.ReadLine() is { } line)
            {
                string command = line.Trim();
                dispatcher.InvokeAsync(commands.TryGetValue(command, out var run) ? run : () => unknown(command));
            }
        })
        {
            IsBackground = true,
        };
        thread.Start();
    }
}
