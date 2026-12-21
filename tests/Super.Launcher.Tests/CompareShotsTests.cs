using Avalonia.Headless.XUnit;
using Avalonia.Threading;

namespace Super.Launcher.Tests;

// Draws every tab to PNGs for side-by-side comparison with the WPF launcher. Runs only when SUPER_LAUNCHER_COMPARE names
// a game folder (a copy, since the recordings tab writes into it) and SUPER_LAUNCHER_SHOTS the output folder.
public sealed class CompareShotsTests
{
    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public async Task DrawsEveryTab(double scale)
    {
        string? folder = Environment.GetEnvironmentVariable("SUPER_LAUNCHER_COMPARE");
        if (folder is null)
        {
            return;
        }

        var window = new MainWindow(new RepoPaths(folder, GameProfile.Load(folder)), background: true);
        WindowShots.ShowNormal(window);
        await CompareRun.Run(window, WindowShots.Folder, scale, async ms =>
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            do
            {
                Dispatcher.UIThread.RunJobs();
                WindowShots.Settle();
                await Task.Delay(20);
            }
            while (DateTime.UtcNow < until);
        });
        window.Close();
    }
}
