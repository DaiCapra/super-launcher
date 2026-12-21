using Avalonia.Threading;

namespace Super.Launcher.Tests;

internal static class Wait
{
    public static void For(Func<bool> condition, int milliseconds = 15000, string? what = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.ElapsedMilliseconds < milliseconds, "Timed out waiting for " + (what ?? "the condition"));
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
    }

    // The same, yielding to the UI thread's loop so its timers run too (DispatcherTimer needs that).
    public static async Task ForAsync(Func<bool> condition, int milliseconds = 15000, string? what = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.ElapsedMilliseconds < milliseconds, "Timed out waiting for " + (what ?? "the condition"));
            await Task.Delay(10);
        }
    }
}
