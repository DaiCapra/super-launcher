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
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);

        for (int round = 1; round <= 4; round++)
        {
            window.KeyTextInput("§");
            await Wait.ForAsync(() => window.StatusText.Text == "Game running", 90000, $"the game to run, round {round}");
            window.KeyTextInput("§");
            await Wait.ForAsync(() => window.StatusText.Text == "Stopped", 10000, $"the game to stop, round {round}");
        }

        window.Close();
    }
}
