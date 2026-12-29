using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

namespace Super.Launcher.Tests;

// Build exe and Run exe on a real, tiny game: it publishes and smoke tests, and the published game it starts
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
        var window = game.OpenWindow();
        window.BuildExeButton.Press();
        Assert.Equal("Publishing", window.StatusText.Text);
        Assert.False(window.PlayButton.IsEnabled);
        await Wait.ForAsync(() => window.StatusText.Text == expectedStatus, 90000, expectedStatus);
        return window;
    }

    [AvaloniaFact]
    public async Task BuildExePublishesAndSmokeTests()
    {
        using var game = PublishGame();
        var window = await OpenAndBuildExeAsync(game, "Exe built");

        Assert.True(File.Exists(game.Paths.PublishedExe));
        Assert.Equal([game.Paths.PublishFolder], Directory.GetFileSystemEntries(game.Paths.Dist));
        Assert.True(window.PlayButton.IsEnabled);
        await LogShowsAsync(window, "Smoke test passed");
        await LogShowsAsync(window, "Built ");
        window.Close();
    }

    [AvaloniaFact]
    public async Task AFailingSmokeTestFailsTheBuild()
    {
        using var game = PublishGame();
        TextFile.Write(Path.Combine(game.Paths.Dist, "fail.txt"), "x");

        var window = await OpenAndBuildExeAsync(game, "Smoke test failed");

        await LogShowsAsync(window, "Smoke test failed with code 3");
        Assert.True(window.PlayButton.IsEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public async Task RunExeStartsThePublishedGameAndItOutlivesTheWindow()
    {
        using var game = PublishGame();
        var window = await OpenAndBuildExeAsync(game, "Exe built");

        window.RunExeButton.Press();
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

    [AvaloniaFact]
    public async Task NativeExeBuildsWithTheGamesScriptInItsOwnFolder()
    {
        using var game = new BuildableGame("LauncherBn",
            """, "smokeArguments": ["--smoke"], "nativePublishScript": "native.ps1" """, Program);
        // Stands in for a native compile: a plain publish into the folder it's given.
        TextFile.Write(Path.Combine(game.Root, "native.ps1"),
            $"param([string]$Output)\ndotnet publish \"$PSScriptRoot/src/{game.Name}.csproj\" -o $Output -v q\nexit $LASTEXITCODE\n");
        var window = game.OpenWindow();
        Assert.True(window.LaunchForm.NativeExeBox.IsVisible);
        window.LaunchForm.NativeExeBox.IsChecked = true;

        window.BuildExeButton.Press();
        await Wait.ForAsync(() => window.StatusText.Text == "Exe built", 90000, "Exe built");

        Assert.True(File.Exists(game.Paths.NativePublishedExe));
        Assert.False(File.Exists(game.Paths.PublishedExe));
        Assert.True(window.LaunchForm.Read().NativeExe);
        window.Close();
    }

    [AvaloniaFact]
    public void AGameWithoutANativeScriptHasNoNativeExe()
    {
        using var game = PublishGame();
        var window = game.OpenWindow();
        window.LaunchForm.NativeExeBox.IsChecked = true;

        Assert.False(window.LaunchForm.NativeExeBox.IsVisible);
        Assert.False(window.LaunchForm.NativeExe);
        window.Close();
    }

    // The log fills on a timer, a moment after the status changes.
    private static Task LogShowsAsync(MainWindow window, string text) =>
        Wait.ForAsync(() => window.LogPanel.Box.Text.Contains(text), 5000, $"\"{text}\" in the log");

    private static Process? Find(BuildableGame game) =>
        Process.GetProcessesByName(game.Name).FirstOrDefault(game.RunsFromFolder);
}
