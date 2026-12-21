using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;

namespace Super.Launcher.Tests;

public sealed class MainWindowTests
{
    [AvaloniaFact]
    public void OpensForAGameFolder()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);

        Assert.True(window.IsVisible);
        Assert.Equal("Test Launcher", window.Title);
        Assert.Equal("Test Launcher", window.TitleText.Text);
        Assert.True(window.PlayView.IsVisible);
        Assert.False(window.SettingsTab.IsVisible);
        Assert.False(window.RecordingsTab.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void ABackgroundWindowOpensOffScreenAndNotMaximized()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths, background: true);
        window.Show();

        Assert.Equal(WindowState.Normal, window.WindowState);
        Assert.False(window.ShowInTaskbar);
        Assert.Equal(new PixelPoint(-20000, -20000), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void ADefaultWindowOpensMaximized()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths);
        window.Show();

        Assert.Equal(WindowState.Maximized, window.WindowState);
        window.Close();
    }

    [AvaloniaFact]
    public void EveryTabShowsItsViewAndHidesTheOthers()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);
        ShowAllTabs(window);

        foreach (var (tab, view) in Tabs(window))
        {
            tab.IsChecked = true;
            WindowShots.Settle();
            foreach (var (_, other) in Tabs(window))
            {
                Assert.Equal(ReferenceEquals(other, view), other.IsVisible);
            }
        }

        window.Close();
    }

    [AvaloniaFact]
    public void TheFooterShowsOnEveryTabButGame()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);

        window.GameTab.IsChecked = true;
        Assert.False(window.Footer.IsVisible);
        Assert.True(window.GameStatusText.IsVisible);
        window.OptionsTab.IsChecked = true;
        Assert.True(window.Footer.IsVisible);
        Assert.False(window.GameStatusText.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void ViewsStayInTheVisualTreeWhenTabsChange()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);
        ShowAllTabs(window);
        var parents = Tabs(window).ToDictionary(pair => pair.View, pair => pair.View.GetVisualParent());

        foreach (var (tab, _) in Tabs(window).Concat(Tabs(window)))
        {
            tab.IsChecked = true;
            WindowShots.Settle();
            foreach (var (_, view) in Tabs(window))
            {
                Assert.True(view.IsAttachedToVisualTree(), $"{view.GetType().Name} left the visual tree.");
                Assert.Same(parents[view], view.GetVisualParent());
            }
        }

        Assert.True(window.GameHost.IsAttachedToVisualTree());
        window.Close();
    }

    [AvaloniaFact]
    public void TheMaximizeButtonSwitchesToRestoreWhileMaximized()
    {
        using var game = new TestGameFolder();
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);
        var maximize = window.MaximizeButton.Content;

        window.WindowState = WindowState.Maximized;
        Assert.NotSame(maximize, window.MaximizeButton.Content);
        Assert.Equal("Restore", ToolTip.GetTip(window.MaximizeButton));
        window.WindowState = WindowState.Normal;
        Assert.Same(maximize, window.MaximizeButton.Content);
        Assert.Equal("Maximize", ToolTip.GetTip(window.MaximizeButton));
        window.Close();
    }

    [AvaloniaFact]
    public void TabsAppearForWhatLauncherJsonHas()
    {
        using var game = new TestGameFolder("""
            {
              "name": "Test",
              "gameProject": "src/Test.csproj",
              "gameRecordFolder": "recordings",
              "recordings": { "script": "record.ps1" },
              "settings": { "tabs": [ { "name": "Game", "file": "settings.json" } ] }
            }
            """);
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);

        Assert.True(window.SettingsTab.IsVisible);
        Assert.True(window.RecordingsTab.IsVisible);
        Assert.True(window.RecorderTab.IsVisible);
        Assert.True(window.GameRecordButton.IsVisible);
        window.Close();
    }

    private static void ShowAllTabs(MainWindow window)
    {
        window.SettingsTab.IsVisible = true;
        window.RecordingsTab.IsVisible = true;
        window.RecorderTab.IsVisible = true;
    }

    private static IEnumerable<(RadioButton Tab, Control View)> Tabs(MainWindow window) =>
    [
        (window.PlayTab, window.PlayView),
        (window.GameTab, window.GameView),
        (window.SettingsTab, window.SettingsView),
        (window.RecordingsTab, window.RecordingsView),
        (window.RecorderTab, window.RecorderView),
        (window.OptionsTab, window.OptionsView),
    ];
}
