using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace Super.Launcher.Tests;

// Draws every tab to a PNG (see WindowShots) and checks that something was drawn.
public sealed class ShotTests
{
    [AvaloniaFact]
    public void DrawsEveryTab()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);
        window.SettingsTab.IsVisible = true;
        window.RecordingsTab.IsVisible = true;
        window.RecorderTab.IsVisible = true;

        var tabs = new (string Name, RadioButton Tab)[]
        {
            ("play", window.PlayTab), ("game", window.GameTab), ("settings", window.SettingsTab),
            ("recordings", window.RecordingsTab), ("recorder", window.RecorderTab), ("options", window.OptionsTab),
        };
        foreach (var (name, tab) in tabs)
        {
            tab.IsChecked = true;
            string file = WindowShots.Save(window, "tab-" + name);
            Assert.True(new FileInfo(file).Length > 1000, file);
        }

        window.Close();
    }

    [AvaloniaFact]
    public void DrawsTheStartupErrorDialog()
    {
        var window = new ErrorWindow("Pass the game's folder as an argument, or start the launcher inside it. The folder must hold a launcher.json.");
        window.Show();

        string file = WindowShots.Save(window, "error-window");
        Assert.True(new FileInfo(file).Length > 1000, file);
    }

    [AvaloniaFact]
    public void DrawsTheTitleBarWithItsSwitches()
    {
        using var game = new TestGameFolder("""
            {
              "name": "Test",
              "gameProject": "src/Test.csproj",
              "gameSoundToggle": true,
              "gameRecordFolder": "recordings",
              "starts": { "normal": [], "quickStart": ["--quick"], "quickload": ["--load"] }
            }
            """);
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);
        window.GamePlayButton.Tag = true;
        window.GameStopButton.Tag = false;
        window.GameStopButton.IsEnabled = true;
        window.GameRecordButton.IsEnabled = true;
        window.GameMuteButton.IsChecked = true;
        window.StartBox.SelectedIndex = 1;
        window.GameTab.IsChecked = true;
        window.OptionsTab.IsChecked = true;

        Assert.True(window.GameMuteButton.IsVisible);
        Assert.True(window.StartBox.IsVisible);
        Assert.True(new FileInfo(WindowShots.Save(window, "titlebar-switches")).Length > 1000);
        window.GameRecordButton.IsChecked = true;
        window.PlayTab.IsChecked = true;
        WindowShots.Save(window, "titlebar-recording");
        window.Close();
    }
}
