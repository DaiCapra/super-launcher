using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Super.Launcher;

// The window's own behaviour: its title, the title bar, maximizing, which tab's view shows, the commands from outside
// and closing. The rest is in the MainWindow.*.cs files: Run (build, play, stop), Game (the Game tab), Record (the
// Record button and Recorder tab), Settings (the saved settings, Options) and Publish (Build exe and the footer). What
// needs no window is in classes of its own: GameBuilder, ExeBuilder, GameRecording and RunningGame.
public partial class MainWindow : Window
{
    private readonly RepoPaths _paths;
    private readonly LauncherLog _log;
    private readonly LoadingSpinner _spinner;
    private readonly MaximizedBounds _maximizedBounds;
    private readonly DispatcherTimer _gameView;
    private readonly TaskbarStatus _taskbar;
    private readonly GameBuilder _builder;
    private readonly GameRecording _recording;

    // Sees the game end its recording by itself. Runs while one is on.
    private readonly DispatcherTimer _recordWatch;

    private RunningGame? _game;
    private RunningGame? _restartingGame;
    private bool _busy;

    // Whether Stop would stop something now: a step or a game. The footer's Build button is Stop while one runs.
    private bool _canStop;

    // While the Recorder tab's fields are being filled in, which mustn't count as an edit.
    private bool _showingRecorder;

    // Set by --background, for tests that drive the launcher while someone uses the desktop: the window opens off
    // screen without taking focus or a taskbar button, the game it holds never gets the keyboard, settings aren't
    // saved, games it didn't start are left alone, and the log also goes to standard output.
    private readonly bool _background;

    public MainWindow(RepoPaths paths, bool background = false)
    {
        _paths = paths;
        _background = background;
        InitializeComponent();
        _log = LogPanel.Log;
        _log.ToConsole = background;
        _builder = new GameBuilder(paths, _log);
        _recording = new GameRecording(paths);
        _recordWatch = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => WatchRecording());
        _spinner = new LoadingSpinner(GameLoading, GameLoadingTime);
        _taskbar = new TaskbarStatus(this);

        WindowCaption.Install(this, TitleBar, MinimizeButton, MaximizeButton, CloseWindowButton);
        WireControls();
        ShowGamePlaying();
        if (!OperatingSystem.IsWindows())
        {
            // Windows resizes a borderless window by itself, and has Defender.
            ResizeGrips.Install(this, Root);
            DefenderHeader.IsVisible = false;
            DefenderPanel.IsVisible = false;
        }

        if (background)
        {
            StayInBackground();
        }
        else
        {
            ListenForCommands();
            InstallShortcut();
        }

        WireKeys();
        ShowProfile();
        // A launcher that was killed while recording left its marker, which the next game would record to.
        EndRecording();
        TryDelete(_recording.OpenFile);

        _maximizedBounds = new MaximizedBounds(this, () => CoverTaskbar);
        CoverTaskbarBox.IsCheckedChanged += OnCoverTaskbarChanged;
        // Opens maximized; restoring gives the XAML's size, centred. A background window stays off screen.
        if (!background)
        {
            WindowState = WindowState.Maximized;
        }

        _maximizedBounds.Apply();
        KeyMenuBlock.Install(this);
        // Windows doesn't say when a window shows inside a hidden one, so the game's window is looked for this often.
        _gameView = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Normal, (_, _) => ShowGameView());
        _log.Add($"{paths.Profile.Name}: {paths.Root}", LogKind.Step);
    }

    // Whether this window is the one driven from outside, off screen.
    public bool InBackground => _background;

    public RepoPaths Paths => _paths;

    // Maximize over the taskbar, as the Options tab has it.
    public bool CoverTaskbar
    {
        get => CoverTaskbarBox.IsChecked == true;
        set => CoverTaskbarBox.IsChecked = value;
    }

    // Each tab with its view, in the order OnTabChanged shows them. The name is the one commands use: "tab play".
    private (string Name, RadioButton Button, Control View)[] Tabs =>
    [
        ("play", PlayTab, PlayView),
        ("game", GameTab, GameView),
        ("options", OptionsTab, OptionsView),
        ("recorder", RecorderTab, RecorderView),
        ("settings", SettingsTab, SettingsView),
        ("recordings", RecordingsTab, RecordingsView),
    ];

    // Off screen, without taking focus or a taskbar button, and driven over standard input.
    private void StayInBackground()
    {
        ShowActivated = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(-20000, -20000);
        GameHost.TakesFocus = false;
        StandardInputCommands.Listen(Dispatcher.UIThread, new Dictionary<string, Action>(TabCommands())
        {
            ["play"] = () => StartPlay(),
            ["stop"] = () => Stop(),
            ["build"] = () => StartBuild(),
        }, command => _log.Add($"Unknown command: {command}", LogKind.Warning));
    }

    // A background launcher is driven over standard input, and leaves the pipe to the one on screen.
    // The pipe goes with the process, which ends when this window closes.
    private void ListenForCommands() => RemoteControl.Listen(RemoteControl.PipeName(_paths.Root),
        (command, write) => Dispatcher.UIThread.InvokeAsync(() => RunCommandAsync(command, write)), CancellationToken.None);

    // The Game tab can lack keyboard focus even after its native game window closes, and a game window that has it
    // never shows the launcher the keys: a system-wide hook sees them.
    private void InstallShortcut()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            var shortcut = new GameShortcut(() => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, () => GameTab.IsChecked == true, TogglePlay, SwitchTab);
            Closed += (_, _) => shortcut.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No hook: the window's own key handling does what it can.
        }
    }

    private void WireKeys()
    {
        // Where there is no hook the window sees the keys itself; with one, a key it swallows never gets here.
        // Tunnelled, so a text box doesn't take Ctrl+Tab first.
        AddHandler(KeyDownEvent, OnShortcutKeyDown, RoutingStrategies.Tunnel);

        // Tunnelled too: the log's editor marks every typed character as handled, though it is read-only.
        AddHandler(TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
        // A game that showed while the launcher was behind another app didn't get the keyboard then, so it gets it
        // when the launcher comes back. After the window has restored its own focus, which activation does first.
        Activated += (_, _) => FocusGameSoon();
    }

    // The game's own parts of the window, from its launcher.json, and the settings saved for it.
    private void ShowProfile()
    {
        var profile = _paths.Profile;
        Title = $"{profile.Name} Launcher";
        TitleText.Text = Title;
        ToolTip.SetTip(BuildExeButton, $"Publish a self-contained Release build to dist/{profile.Name} and smoke test it.");
        LaunchForm.Load(profile);
        LaunchForm.ModeChanged += ShowStartEnabled;
        LaunchForm.ConfigurationPicked += OnConfigurationPicked;
        var saved = LaunchSettings.Load(_paths.SettingsFile);
        ShowSettings(saved);
        if (profile.Settings is { Tabs.Length: > 0 } settingsProfile)
        {
            SettingsTab.IsVisible = true;
            SettingsView.Load(_paths.Root, settingsProfile, saved.SettingsTab);
            SettingsView.TabChanged += SaveSettings;
            SettingsView.Files!.Failed += message => _log.Add(message, LogKind.Warning);
        }

        if (profile.Recordings is { } recordingsProfile)
        {
            RecordingsTab.IsVisible = true;
            RecordingsView.Load(_paths, recordingsProfile);
            Closed += (_, _) => RecordingsView.Close();
        }

        ExclusionFolderList.ItemsSource = DefenderExclusions.Folders(_paths);
        StartBox.IsVisible = profile.Starts is not null;
        GameMuteButton.IsVisible = profile.GameSoundToggle && !_background;
        GameMuteButton.IsChecked = File.Exists(_paths.GameMuteFile);
        GameRecordButton.IsVisible = RecorderTab.IsVisible = _paths.GameRecordFolder is not null && !_background;
    }

    private void WireControls()
    {
        foreach (var (_, button, _) in Tabs)
        {
            button.IsCheckedChanged += OnTabChanged;
        }

        // A filter is saved when clicked: a launcher that's killed, as a rebuild does, never gets to save on closing.
        foreach (var filter in new[] { LogPanel.InfoFilter, LogPanel.WarningsFilter, LogPanel.ErrorsFilter })
        {
            filter.Click += (_, _) => SaveSettings();
        }

        GamePlayButton.Click += (_, _) => TogglePlay();
        GameStopButton.Click += (_, _) => Stop();
        PlayButton.Click += (_, _) => TogglePlay();
        BuildButton.Click += (_, _) => BuildOrStop();
        BuildExeButton.Click += (_, _) => BuildExe();
        RunExeButton.Click += (_, _) => RunExe();
        ClearLogButton.Click += (_, _) => _log.Clear();
        OpenLogsButton.Click += (_, _) => OpenFolder(_paths.Logs);
        OpenDistButton.Click += (_, _) => OpenFolder(_paths.Dist);
        GameMuteButton.Click += (_, _) => OnGameMuteChanged();
        GameRecordButton.Click += (_, _) => OnGameRecordChanged();
        BrowseRecordFolderButton.Click += async (_, _) => await BrowseRecordFolderAsync();
        OpenRecordFolderButton.Click += (_, _) => OpenRecordFolder();
        AddExclusionsButton.Click += (_, _) => ChangeExclusionsAsync(add: true);
        RemoveExclusionsButton.Click += (_, _) => ChangeExclusionsAsync(add: false);
        foreach (var box in new[] { RecordFolderBox, RecordNameBox })
        {
            box.LostFocus += OnRecorderChanged;
            box.TextChanged += OnRecorderEdited;
        }

        RecordHeightBox.SelectionChanged += OnRecorderChanged;
        RecordFpsBox.SelectionChanged += OnRecorderChanged;
    }

    private Dictionary<string, Action> TabCommands() =>
        Tabs.ToDictionary(tab => $"tab {tab.Name}", tab => (Action)(() => tab.Button.IsChecked = true));

    // A command from another process (see RemoteControl). Play is done when the game's window shows, Build when the
    // build ends, and write gets the lines logged until then.
    internal async Task<int> RunCommandAsync(string command, Action<string> write)
    {
        switch (command)
        {
            case "status":
                write($"Launcher: {StatusText.Text}");
                write(_game is null ? "Game: none" : "Game: running");
                return RemoteControl.Worked;
            case "stop":
                await StopAsync();
                write("Stopped");
                return RemoteControl.Worked;
            case "play" or "build":
                if (_busy || _log.Echo is not null)
                {
                    write($"Busy: {StatusText.Text}");
                    return RemoteControl.Failed;
                }

                _log.Echo = write;
                try
                {
                    bool worked = await (command == "play" ? StartPlay() : StartBuild());
                    write(StatusText.Text ?? "");
                    return worked ? RemoteControl.Worked : RemoteControl.Failed;
                }
                finally
                {
                    _log.Echo = null;
                }
            default:
                if (TabCommands().TryGetValue(command, out var run))
                {
                    run();
                    return RemoteControl.Worked;
                }

                write($"Unknown command: {command}");
                return RemoteControl.Failed;
        }
    }

    private void OnCoverTaskbarChanged(object? sender, RoutedEventArgs e)
    {
        SaveSettings();
        _maximizedBounds.Apply();
    }

    private void OnTabChanged(object? sender, RoutedEventArgs e)
    {
        bool game = GameTab.IsChecked == true;
        bool settings = SettingsTab.IsChecked == true;
        if (settings != SettingsView.IsVisible)
        {
            SettingsView.Flush();
        }

        // Only IsVisible changes, never the tree: a view that left it would destroy the game's native window.
        foreach (var (_, button, view) in Tabs)
        {
            view.IsVisible = button.IsChecked == true;
        }

        if (settings)
        {
            SettingsView.Shown();
        }

        if (RecordingsTab.IsChecked == true)
        {
            RecordingsView.Shown();
        }

        Footer.IsVisible = !game;
        GameStatusText.IsVisible = game;
        if (game)
        {
            FocusGameSoon();
        }
    }

    // § toggles Play and Stop, except in a text box, where it types.
    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (e.Text == "§" && e.Source is not TextBox { IsReadOnly: false, IsEffectivelyVisible: true })
        {
            e.Handled = true;
            TogglePlay();
        }
    }

    // Ctrl+Tab, where there is no hook to see it.
    private void OnShortcutKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            SwitchTab();
        }
    }

    // Ctrl+Tab goes from the Game tab to Play, and from any other tab to Game.
    private void SwitchTab() => (GameTab.IsChecked == true ? PlayTab : GameTab).IsChecked = true;

    // What § and the Play buttons do: stop the game or its build, or play when there is none.
    private void TogglePlay()
    {
        if (_canStop)
        {
            Stop();
        }
        else if (PlayButton.IsEnabled)
        {
            StartPlay();
        }
    }

    // Saves, then stops what the window started. Avalonia lets Closing be canceled and waited on; nothing here waits,
    // as in WPF, so the game's kill is done before the window goes.
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        SaveSettings();
        SettingsView.Flush();
        _builder.RequestStop();
        if (_restartingGame is { } current)
        {
            SetRestartStatus(current, "canceled");
        }

        _builder.KillStep();
        EndRecording();

        // A plain game keeps running. dotnet watch has no window of its own, so it would be left with no way to stop it.
        if (_game is { Watches: true } game)
        {
            game.Process.Kill();
        }

        base.OnClosing(e);
        if (!e.Cancel)
        {
            GameHost.Destroy();
        }
    }
}
