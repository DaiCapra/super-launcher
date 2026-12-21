using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Super.Launcher.Tests;

// What the window does apart from its layout: the saved settings, the buttons while busy, commands from outside,
// the shortcuts and the Recorder tab.
public sealed class MainWindowBehaviourTests
{
    // A game folder with its own name, so its settings file under the user's profile is its own, removed on Dispose.
    private sealed class OwnGame : IDisposable
    {
        private readonly TestGameFolder _folder;

        public OwnGame(string extra = "")
        {
            Name = "LauncherTest" + Guid.NewGuid().ToString("N")[..8];
            _folder = new TestGameFolder($$"""{ "name": "{{Name}}", "gameProject": "src/Test.csproj"{{extra}} }""");
        }

        public string Name { get; }

        public RepoPaths Paths => _folder.Paths;

        public void Dispose()
        {
            string settings = Path.GetDirectoryName(Paths.SettingsFile)!;
            _folder.Dispose();
            if (Directory.Exists(settings))
            {
                Directory.Delete(settings, recursive: true);
            }
        }
    }

    private static MainWindow Open(OwnGame game)
    {
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window);
        return window;
    }

    [AvaloniaFact]
    public void SettingsGoThroughTheWindowAndBack()
    {
        using var game = new OwnGame(""", "gameRecordFolder": "recordings", "starts": { "quickStart": ["--quick"], "quickload": ["--load"] }""");
        var window = Open(game);
        var settings = new LaunchSettings
        {
            Mode = LaunchMode.HotReload,
            Start = StartKind.Quickload,
            CoverTaskbar = true,
            ShowLogInfo = false,
            ShowLogWarnings = true,
            ShowLogErrors = false,
            RecordFolder = "clips",
            RecordFileName = "{game}-take",
            RecordFramesPerSecond = 30,
            RecordHeight = 1080,
        };

        window.ShowSettings(settings);
        var read = window.ReadSettings();

        Assert.Equal(LaunchMode.HotReload, read.Mode);
        Assert.Equal(StartKind.Quickload, read.Start);
        Assert.True(read.CoverTaskbar);
        Assert.True(window.CoverTaskbar);
        Assert.False(read.ShowLogInfo);
        Assert.True(read.ShowLogWarnings);
        Assert.False(read.ShowLogErrors);
        Assert.Equal("clips", read.RecordFolder);
        Assert.Equal("{game}-take", read.RecordFileName);
        Assert.Equal(30, read.RecordFramesPerSecond);
        Assert.Equal(1080, read.RecordHeight);
        window.Close();
    }

    [AvaloniaFact]
    public void SavedSettingsComeBackWhenTheWindowOpensAgain()
    {
        using var game = new OwnGame();
        var window = Open(game);
        window.CoverTaskbar = true;
        window.LogPanel.ShowInfo = false;
        window.RecordNameBox.Text = "saved-name";
        window.SaveSettings();
        window.Close();

        var saved = LaunchSettings.Load(game.Paths.SettingsFile);
        Assert.True(saved.CoverTaskbar);
        Assert.False(saved.ShowLogInfo);
        Assert.Equal("saved-name", saved.RecordFileName);

        var again = Open(game);
        Assert.True(again.CoverTaskbar);
        Assert.False(again.LogPanel.ShowInfo);
        again.Close();
    }

    [AvaloniaFact]
    public void ABackgroundWindowSavesNothing()
    {
        using var game = new OwnGame();
        var window = new MainWindow(game.Paths, background: true);
        window.Show();
        window.CoverTaskbar = true;
        window.SaveSettings();
        window.Close();

        Assert.False(File.Exists(game.Paths.SettingsFile));
    }

    [AvaloniaFact]
    public void TheCoverTaskbarBoxIsSavedWhenClicked()
    {
        using var game = new OwnGame();
        var window = Open(game);

        window.CoverTaskbarBox.IsChecked = true;

        Assert.True(LaunchSettings.Load(game.Paths.SettingsFile).CoverTaskbar);
        window.Close();
    }

    [AvaloniaFact]
    public void BusyDisablesPlayAndBuildExeAndTurnsBuildIntoStop()
    {
        using var game = new OwnGame();
        var window = Open(game);
        Assert.True(window.PlayButton.IsEnabled);
        Assert.Equal("Build", window.BuildButton.Content);
        Assert.False(window.GameStopButton.IsEnabled);
        Assert.Equal(0, window.Progress.Opacity);

        window.SetBusy(true, "Building");

        Assert.False(window.PlayButton.IsEnabled);
        Assert.False(window.BuildExeButton.IsEnabled);
        Assert.False(window.RunExeButton.IsEnabled);
        Assert.Equal("Stop", window.BuildButton.Content);
        Assert.True(window.BuildButton.IsEnabled);
        Assert.True(window.GameStopButton.IsEnabled);
        Assert.Equal(true, window.GamePlayButton.Tag);
        Assert.Equal(false, window.GameStopButton.Tag);
        Assert.Equal(1, window.Progress.Opacity);
        Assert.True(window.Progress.IsIndeterminate);
        Assert.Equal("Building", window.StatusText.Text);

        window.SetBusy(false, "Ready");

        Assert.True(window.PlayButton.IsEnabled);
        Assert.True(window.BuildExeButton.IsEnabled);
        Assert.Equal("Build", window.BuildButton.Content);
        Assert.False(window.GameStopButton.IsEnabled);
        Assert.Equal(false, window.GamePlayButton.Tag);
        Assert.Equal(true, window.GameStopButton.Tag);
        Assert.Equal(0, window.Progress.Opacity);
        window.Close();
    }

    [AvaloniaFact]
    public void TheWindowInEachStateDrawsToAPicture()
    {
        using var game = new OwnGame(""", "gameRecordFolder": "recordings", "gameSoundToggle": true """);
        var window = Open(game);
        foreach (var (name, busy, status) in new[] { ("idle", false, "Ready"), ("busy", true, "Building") })
        {
            window.SetBusy(busy, status);
            string path = WindowShots.Save(window, "game-window-" + name);
            Assert.True(new FileInfo(path).Length > 1000);
        }

        window.SetBusy(false, "Ready");
        window.Close();
    }

    [AvaloniaFact]
    public void TheTaskbarIconChangesWhileBusyAndComesBack()
    {
        using var game = new OwnGame();
        var window = Open(game);
        var original = window.Icon;

        window.SetBusy(true, "Building");
        Assert.NotNull(window.Icon);
        Assert.NotSame(original, window.Icon);
        window.SetBusy(false, "Ready");
        Assert.Same(original, window.Icon);
        window.SetBusy(false, "Start failed", failed: true);
        Assert.NotNull(window.Icon);
        Assert.NotSame(original, window.Icon);
        window.Close();
    }

    [AvaloniaFact]
    public async Task StatusAndTabCommandsAnswer()
    {
        using var game = new OwnGame();
        var window = Open(game);
        var lines = new List<string>();

        int code = await window.RunCommandAsync("status", lines.Add);
        Assert.Equal(RemoteControl.Worked, code);
        Assert.Equal(["Launcher: Ready", "Game: none"], lines);

        Assert.Equal(RemoteControl.Worked, await window.RunCommandAsync("tab options", lines.Add));
        Assert.True(window.OptionsTab.IsChecked);
        Assert.True(window.OptionsView.IsVisible);
        Assert.Equal(RemoteControl.Worked, await window.RunCommandAsync("tab game", lines.Add));
        Assert.True(window.GameTab.IsChecked);

        lines.Clear();
        Assert.Equal(RemoteControl.Failed, await window.RunCommandAsync("dance", lines.Add));
        Assert.Equal(["Unknown command: dance"], lines);
        window.Close();
    }

    [AvaloniaFact]
    public async Task StopWithNothingRunningSaysSo()
    {
        using var game = new OwnGame();
        var window = Open(game);
        var lines = new List<string>();

        Assert.Equal(RemoteControl.Worked, await window.RunCommandAsync("stop", lines.Add));

        Assert.Equal(["Stopped"], lines);
        window.Close();
    }

    [AvaloniaFact]
    public async Task PlayAndBuildAnswerBusyWhileBusy()
    {
        using var game = new OwnGame();
        var window = Open(game);
        window.SetBusy(true, "Building");
        var lines = new List<string>();

        Assert.Equal(RemoteControl.Failed, await window.RunCommandAsync("play", lines.Add));
        Assert.Equal(RemoteControl.Failed, await window.RunCommandAsync("build", lines.Add));

        Assert.Equal(["Busy: Building", "Busy: Building"], lines);
        window.SetBusy(false, "Ready");
        window.Close();
    }

    [AvaloniaFact]
    public void CtrlTabSwitchesBetweenTheGameTabAndOthers()
    {
        using var game = new OwnGame();
        var window = Open(game);

        PressCtrlTab(window);
        Assert.True(window.GameTab.IsChecked);
        PressCtrlTab(window);
        Assert.True(window.PlayTab.IsChecked);
        window.OptionsTab.IsChecked = true;
        PressCtrlTab(window);
        Assert.True(window.GameTab.IsChecked);
        window.Close();
    }

    [AvaloniaFact]
    public void TabAloneDoesNotSwitchTabs()
    {
        using var game = new OwnGame();
        var window = Open(game);

        window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Tab });

        Assert.True(window.PlayTab.IsChecked);
        window.Close();
    }

    [AvaloniaFact]
    public void TheSectionSignStopsABuildAndIsHandled()
    {
        using var game = new OwnGame();
        var window = Open(game);
        window.SetBusy(true, "Building");

        // While a build runs, § means Stop, which marks the run as stopped.
        var typed = new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "§" };
        window.RaiseEvent(typed);

        Assert.True(typed.Handled);
        window.SetBusy(false, "Ready");
        window.Close();
    }

    [AvaloniaFact]
    public void TheSectionSignPlaysWithTheLogFocusedButTypesInATextBox()
    {
        using var game = new OwnGame();
        var window = Open(game);
        window.SetBusy(true, "Building");
        int seen = 0;
        // Inside the window, so it runs after the window's own handler and before the focused control.
        ((Control)window.Content!).AddHandler(InputElement.TextInputEvent, (_, e) => seen += e.Handled ? 1 : 0, RoutingStrategies.Tunnel, handledEventsToo: true);

        var log = window.GetVisualDescendants().OfType<AvaloniaEdit.Editing.TextArea>().First();
        log.Focus();
        Assert.True(log.IsFocused);
        window.KeyTextInput("§");
        Assert.Equal(1, seen);

        var box = window.GetVisualDescendants().OfType<TextBox>().First(box => box is { IsReadOnly: false, IsEffectivelyVisible: true, IsEffectivelyEnabled: true });
        box.Focus();
        Assert.True(box.IsFocused);
        window.KeyTextInput("§");
        Assert.Equal(1, seen);
        Assert.Contains("§", box.Text);
        window.SetBusy(false, "Ready");
        window.Close();
    }

    [AvaloniaFact]
    public void PlayIsTheDefaultButton()
    {
        using var game = new OwnGame();
        var window = Open(game);

        Assert.True(window.PlayButton.IsDefault);
        window.Close();
    }

    [AvaloniaFact]
    public void TheRecorderPreviewFollowsTheFields()
    {
        using var game = new OwnGame(""", "gameRecordFolder": "recordings" """);
        var window = Open(game);
        window.RecorderTab.IsChecked = true;

        window.RecordNameBox.Text = "clip-{game}";
        window.RecordFolderBox.Text = "out";
        WindowShots.Settle();

        string expected = Path.Combine(game.Paths.Root, "out", $"clip-{game.Name}.mp4");
        Assert.Equal(expected, window.RecordPreview.Text);

        window.RecordFolderBox.Text = "";
        WindowShots.Settle();
        Assert.StartsWith(Path.Combine(game.Paths.Root, "recordings"), window.RecordPreview.Text);

        window.RecordFolderBox.Text = "bad\0folder";
        WindowShots.Settle();
        Assert.StartsWith("That folder can't be used:", window.RecordPreview.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void TheRecorderListsHeightsAndRates()
    {
        using var game = new OwnGame(""", "gameRecordFolder": "recordings" """);
        var window = Open(game);

        Assert.Equal(RecorderOutput.Heights.Length, window.RecordHeightBox.ItemCount);
        Assert.Equal(RecorderOutput.FrameRates.Length, window.RecordFpsBox.ItemCount);
        Assert.Equal(60, window.RecordFpsBox.SelectedItem);
        window.RecordFpsBox.SelectedItem = 24;
        Assert.Equal(24, window.ReadSettings().RecordFramesPerSecond);
        window.Close();
    }

    [AvaloniaFact]
    public void RecordingStartsOnlyWithAGameRunning()
    {
        using var game = new OwnGame(""", "gameRecordFolder": "recordings" """);
        var window = Open(game);

        Assert.False(window.GameRecordButton.IsEnabled);
        window.GameRecordButton.IsChecked = true;
        window.GameRecordButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.False(window.GameRecordButton.IsChecked);
        Assert.False(File.Exists(game.Paths.GameRecordFile));
        window.Close();
    }

    [AvaloniaFact]
    public void MuteWritesAndRemovesItsMarkerFile()
    {
        using var game = new OwnGame(""", "gameSoundToggle": true """);
        var window = Open(game);
        Assert.True(window.GameMuteButton.IsVisible);

        window.GameMuteButton.IsChecked = true;
        window.GameMuteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(File.Exists(game.Paths.GameMuteFile));

        window.GameMuteButton.IsChecked = false;
        window.GameMuteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(File.Exists(game.Paths.GameMuteFile));
        window.Close();
    }

    [AvaloniaFact]
    public void TheGameHostHasNoWindowUntilItIsOnScreen()
    {
        using var game = new OwnGame();
        var window = Open(game);

        // Headless has no native windows to put the host in, and nothing is running either.
        Assert.False(window.GameHost.HasGame);
        Assert.Equal(IntPtr.Zero, window.GameHost.Container);
        window.Close();
    }

    private static void PressCtrlTab(MainWindow window) => window.RaiseEvent(new KeyEventArgs
    {
        RoutedEvent = InputElement.KeyDownEvent,
        Key = Key.Tab,
        KeyModifiers = KeyModifiers.Control,
    });
}
