using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Super.Launcher.Tests;

// Build exe and Run exe on a real, tiny game: it publishes, smoke tests and zips, and the published game it starts
// outlives the window. Slow (a dotnet publish), so one game serves the checks that need one.
public sealed class BuildExeTests
{
    private const string Program = """
        if (args.Contains("--smoke"))
        {
            // The second argument names a file whose presence makes the smoke test fail.
            if (args.Length > 1 && File.Exists(args[1])) { Console.WriteLine("smoke: failing"); return 3; }
            Console.WriteLine("smoke ok");
            return 0;
        }
        while (true) { Thread.Sleep(200); }
        """;

    private static BuildableGame PublishGame() =>
        new("LauncherBx", """, "smokeArguments": ["--smoke", "{dist}/fail.txt"]""", Program);

    private static async Task<MainWindow> OpenAndBuildExeAsync(BuildableGame game, string expectedStatus)
    {
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);
        window.BuildExeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("Publishing", window.StatusText.Text);
        Assert.False(window.PlayButton.IsEnabled);
        await Wait.ForAsync(() => window.StatusText.Text == expectedStatus, 90000, expectedStatus);
        return window;
    }

    [AvaloniaFact]
    public async Task BuildExePublishesSmokeTestsAndZips()
    {
        using var game = PublishGame();
        var window = await OpenAndBuildExeAsync(game, "Exe built");

        Assert.True(File.Exists(game.Paths.PublishedExe));
        Assert.Single(Directory.GetFiles(game.Paths.Dist, "*.zip"));
        Assert.True(window.PlayButton.IsEnabled);
        await LogShowsAsync(window, "Smoke test passed");
        await LogShowsAsync(window, "Built ");
        window.Close();
    }

    [AvaloniaFact]
    public async Task AFailingSmokeTestStopsBeforeTheZip()
    {
        using var game = PublishGame();
        Directory.CreateDirectory(game.Paths.Dist);
        File.WriteAllText(Path.Combine(game.Paths.Dist, "fail.txt"), "x");

        var window = await OpenAndBuildExeAsync(game, "Smoke test failed");

        Assert.Empty(Directory.GetFiles(game.Paths.Dist, "*.zip"));
        await LogShowsAsync(window, "Smoke test failed with code 3");
        Assert.True(window.PlayButton.IsEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public async Task RunExeStartsThePublishedGameAndItOutlivesTheWindow()
    {
        using var game = PublishGame();
        var window = await OpenAndBuildExeAsync(game, "Exe built");

        window.RunExeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Wait.ForAsync(() => Find(game) is not null, 15000, "the published game");
        var running = Find(game)!;
        string exe = running.MainModule!.FileName;
        Assert.Equal(BuildableGame.RealPath(Path.GetFullPath(game.Paths.PublishedExe)), exe, ignoreCase: true);

        // Its output isn't logged, and closing the window leaves it running.
        window.Close();
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.False(running.HasExited);
        running.Kill(entireProcessTree: true);
        running.WaitForExit(5000);
    }

    // The log fills on a timer, a moment after the status changes.
    private static Task LogShowsAsync(MainWindow window, string text) =>
        Wait.ForAsync(() => window.LogPanel.Box.Text.Contains(text), 5000, $"\"{text}\" in the log");

    private static Process? Find(BuildableGame game) =>
        Process.GetProcessesByName(game.Name).FirstOrDefault(game.RunsFromFolder);
}
