using Avalonia.Controls;

namespace Super.Launcher.Tests;

// The log alone in a window, and filling it.
internal static class LogPage
{
    public static (Window Window, LogPanel Panel) Host()
    {
        var panel = new LogPanel();
        return (Ui.Show(panel, 600, 300), panel);
    }

    // Adds "text 0", "text 1" and so on.
    public static void AddLines(this LauncherLog log, string text, int count)
    {
        for (int i = 0; i < count; i++)
        {
            log.Add($"{text} {i}");
        }
    }

    // Shows what was added without waiting for the log's timer.
    public static void Settle(this LauncherLog log)
    {
        log.Flush();
        WindowShots.Settle();
    }
}
