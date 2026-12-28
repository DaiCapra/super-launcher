using Avalonia.Headless;
using Avalonia.Headless.XUnit;

namespace Super.Launcher.Tests;

// Starting and stopping a real, tiny game with the section sign, over and over.
public sealed class PlayFlowTests
{
    [AvaloniaFact]
    public async Task EachSectionSignStartsOrStopsTheGame()
    {
        using var game = new BuildableGame("LauncherPlay", "", "while (true) { Thread.Sleep(200); }");
        var window = game.OpenWindow();

        for (int round = 1; round <= 4; round++)
        {
            window.KeyTextInput("§");
            await Wait.ForAsync(() => window.StatusText.Text == "Game running", 90000, $"the game to run, round {round}");
            window.KeyTextInput("§");
            await Wait.ForAsync(() => window.StatusText.Text == "Stopped", 10000, $"the game to stop, round {round}");
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task ThePlayButtonsStopARunningGame()
    {
        using var game = new BuildableGame("LauncherPlayButtons", "", "while (true) { Thread.Sleep(200); }");
        var window = game.OpenWindow();

        foreach (var button in new[] { window.PlayButton, window.GamePlayButton })
        {
            button.Press();
            await Wait.ForAsync(() => window.StatusText.Text == "Game running", 90000, "the game to run");
            Assert.Equal("Stop", window.PlayButton.Content);
            Assert.Equal("Build", window.BuildButton.Content);
            Assert.True(button.IsEnabled);

            button.Press();
            await Wait.ForAsync(() => window.StatusText.Text == "Stopped", 10000, "the game to stop");
            Assert.Equal("Play", window.PlayButton.Content);
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task ABuildNamesTheProjectsItBuilds()
    {
        using var game = new BuildableGame("LauncherProgress", "", "return;");
        var window = game.OpenWindow();
        var statuses = new List<string?>();
        window.StatusText.PropertyChanged += (_, change) =>
        {
            if (change.Property == Avalonia.Controls.TextBlock.TextProperty)
            {
                statuses.Add(change.NewValue as string);
            }
        };

        window.BuildButton.Press();
        await Wait.ForAsync(() => window.StatusText.Text is "Built" or "Build failed", 90000, "the full build");
        Assert.Equal("Built", window.StatusText.Text);
        Assert.Contains($"Full build: built {game.Name}", statuses);

        game.Write("src/Program.cs", "Console.WriteLine();");
        window.BuildButton.Press();
        // Built is still shown until the press is handled, so wait for the project first.
        await Wait.ForAsync(() => statuses.Contains($"Building {game.Name} (1 of 1)"), 90000, "the project to build");
        await Wait.ForAsync(() => window.StatusText.Text == "Built", 90000, "the fast build");

        window.Close();
    }
}
