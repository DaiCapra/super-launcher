using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Super.Launcher;

public partial class MainWindow : Window
{
    private readonly RepoPaths _paths;
    private readonly LauncherLog _log;
    private readonly LoadingSpinner _spinner;
    private readonly MaximizedBounds _maximizedBounds;
    private readonly DispatcherTimer _gameView;
    private readonly TaskbarStatus _taskbar;

    private RunningProcess? _step;
    private RunningProcess? _game;
    private bool _gameWatches;

    // Whether the running game's window has been in the Game tab. Once it has gone, the game is closing, not loading.
    private bool _gameWindowShown;
    private bool _gameInRestartSlot;
    private RunningProcess? _restartingGame;
    private TaskCompletionSource<bool>? _restartSave;
    private bool _busy;
    private bool _stopRequested;

    // Whether Stop would stop something now: a step or a game. The footer's Build button is Stop while one runs.
    private bool _canStop;

    // The video the running game records, while the Record button is on, and the timer that sees the game end it.
    private string? _recordingVideo;

    // While the Recorder tab's fields are being filled in, which mustn't count as an edit.
    private bool _showingRecorder;
    private readonly DispatcherTimer _recordWatch;

    // Set by --background, for tests that drive the launcher while someone uses the desktop: the window opens off
    // screen without taking focus or a taskbar button, the game it holds never gets the keyboard, settings aren't
    // saved, games it didn't start are left alone, and the log also goes to standard output.
    private readonly bool _background;

    // A game that built: its plan, how long the build took, the paths (slot) it built in and the command that starts it.
    private sealed record PreparedGame(LaunchPlan Plan, double BuildSeconds, RepoPaths Paths, Command Game);

    public MainWindow(RepoPaths paths, bool background = false)
    {
        _paths = paths;
        _background = background;
        InitializeComponent();
        _log = new LauncherLog(LogBox, (InfoFilter, InfoCount), (WarningsFilter, WarningsCount), (ErrorsFilter, ErrorsCount), toConsole: background);
        _spinner = new LoadingSpinner(GameLoading, GameLoadingTime);
        _taskbar = new TaskbarStatus(this);
        // A filter is saved when clicked: a launcher that's killed, as a rebuild does, never gets to save on closing.
        foreach (var filter in new[] { InfoFilter, WarningsFilter, ErrorsFilter })
        {
            filter.Click += (_, _) => SaveSettings();
        }
        WindowCaption.Install(this, TitleBar, MinimizeButton, MaximizeButton, CloseWindowButton);
        ShowGamePlaying();
        if (background)
        {
            ShowActivated = false;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -20000;
            Top = -20000;
            GameHost.TakesFocus = false;
            StandardInputCommands.Listen(Dispatcher, new Dictionary<string, Action>(TabCommands())
            {
                ["play"] = () => StartPlay(),
                ["stop"] = () => Stop(this, new RoutedEventArgs()),
                ["build"] = () => StartBuild(),
            }, command => _log.Add($"Unknown command: {command}", LogKind.Warning));
        }
        else
        {
            // A background launcher is driven over standard input, and leaves the pipe to the one on screen.
            // The pipe goes with the process, which ends when this window closes.
            RemoteControl.Listen(RemoteControl.PipeName(paths.Root),
                (command, write) => Dispatcher.InvokeAsync(() => RunCommandAsync(command, write)).Task.Unwrap(), CancellationToken.None);
            // The Game tab can lack WPF keyboard focus even after its native game window closes.
            var shortcut = new GameShortcut(this, () => GameTab.IsChecked == true, TogglePlay, SwitchTab);
            Closed += (_, _) => shortcut.Dispose();
        }
        // A game that showed while the launcher was behind another app didn't get the keyboard then, so it gets it
        // when the launcher comes back. After WPF has restored its own focus, which activation does first.
        Activated += (_, _) => Dispatcher.InvokeAsync(FocusGameIfSelected, DispatcherPriority.Input);
        Title = $"{paths.Profile.Name} Launcher";
        TitleText.Text = Title;
        BuildExeButton.ToolTip = $"Publish a self-contained Release build to dist/{paths.Profile.Name}, smoke test it and zip it.";
        LaunchForm.Load(paths.Profile);
        LaunchForm.ModeChanged += ShowStartEnabled;
        LaunchForm.ConfigurationPicked += OnConfigurationPicked;
        var saved = LaunchSettings.Load(paths.SettingsFile);
        ShowSettings(saved);
        if (paths.Profile.Settings is { Tabs.Length: > 0 } settingsProfile)
        {
            SettingsTab.Visibility = Visibility.Visible;
            SettingsView.Load(paths.Root, settingsProfile, saved.SettingsTab);
            SettingsView.TabChanged += SaveSettings;
            SettingsView.Files!.Failed += message => _log.Add(message, LogKind.Warning);
        }
        if (paths.Profile.Recordings is { } recordingsProfile)
        {
            RecordingsTab.Visibility = Visibility.Visible;
            RecordingsView.Load(paths, recordingsProfile);
            Closed += (_, _) => RecordingsView.Close();
        }
        ExclusionFolderList.ItemsSource = DefenderExclusions.Folders(paths);
        StartBox.Visibility = Shown(paths.Profile.Starts is not null);
        GameMuteButton.Visibility = Shown(paths.Profile.GameSoundToggle && !background);
        GameMuteButton.IsChecked = File.Exists(paths.GameMuteFile);
        GameRecordButton.Visibility = Shown(paths.GameRecordFolder is not null && !background);
        RecorderTab.Visibility = GameRecordButton.Visibility;
        _recordWatch = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => WatchRecording(), Dispatcher);
        // A launcher that was killed while recording left its marker, which the next game would record to.
        EndRecording();
        File.Delete(paths.GameRecordFile + ".open");

        _maximizedBounds = new MaximizedBounds(this, () => CoverTaskbarBox.IsChecked == true);
        // Opens maximized; restoring gives the XAML's size, centred. A background window stays off screen.
        if (!background)
        {
            WindowState = WindowState.Maximized;
        }
        KeyMenuBlock.Install(this);
        // Windows doesn't say when a window shows inside a hidden one, so the game's window is looked for this often.
        _gameView = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Normal, (_, _) => ShowGameView(), Dispatcher);
        _log.Add($"{paths.Profile.Name}: {paths.Root}", LogKind.Step);
    }

    private Dictionary<string, Action> TabCommands() => new()
    {
        ["tab play"] = () => PlayTab.IsChecked = true,
        ["tab game"] = () => GameTab.IsChecked = true,
        ["tab options"] = () => OptionsTab.IsChecked = true,
        ["tab settings"] = () => SettingsTab.IsChecked = true,
        ["tab recordings"] = () => RecordingsTab.IsChecked = true,
        ["tab recorder"] = () => RecorderTab.IsChecked = true,
    };

    // A command from another process (see RemoteControl). Play is done when the game's window shows, Build when the
    // build ends, and write gets the lines logged until then.
    private async Task<int> RunCommandAsync(string command, Action<string> write)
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
                    write(StatusText.Text);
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

    private void OnCoverTaskbarChanged(object sender, RoutedEventArgs e)
    {
        // Also fires while the constructor shows the saved settings, before there is anything to apply.
        if (_maximizedBounds is null)
        {
            return;
        }

        SaveSettings();
        _maximizedBounds.Apply();
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        // Checked fires while InitializeComponent is still building the window, before the views exist.
        if (PlayView is null || OptionsView is null || GameView is null || SettingsView is null || RecordingsView is null || RecorderView is null)
        {
            return;
        }

        bool settings = SettingsTab.IsChecked == true;
        if (settings != SettingsView.IsVisible)
        {
            SettingsView.Flush();
        }

        bool game = GameTab.IsChecked == true;
        PlayView.Visibility = Shown(PlayTab.IsChecked == true);
        GameView.Visibility = Shown(game);
        OptionsView.Visibility = Shown(OptionsTab.IsChecked == true);
        RecorderView.Visibility = Shown(RecorderTab.IsChecked == true);
        SettingsView.Visibility = Shown(settings);
        if (settings)
        {
            SettingsView.UpdateLayout();
            SettingsView.Shown();
        }
        RecordingsView.Visibility = Shown(RecordingsTab.IsChecked == true);
        if (RecordingsTab.IsChecked == true)
        {
            RecordingsView.Shown();
        }
        Footer.Visibility = Shown(!game);
        GameStatusText.Visibility = Shown(game);
        if (game)
        {
            Dispatcher.InvokeAsync(FocusGameIfSelected, DispatcherPriority.Input);
        }
    }

    private void FocusGameIfSelected()
    {
        if (GameTab.IsChecked == true)
        {
            GameHost.FocusGame();
        }
    }

    // Shows the Game tab's host while a game's window is in it, and hides it the moment the window goes, so the view
    // clears as soon as the game starts closing. Runs while a game does, and once more after it ends.
    private void ShowGameView()
    {
        _gameView.IsEnabled = _game is not null;
        bool shown = GameHost.HasGame;
        if (shown != (GameHost.Visibility == Visibility.Visible))
        {
            GameHost.Visibility = shown ? Visibility.Visible : Visibility.Hidden;
            if (shown)
            {
                _gameWindowShown = true;
                GameHost.Fit();
                FocusGameIfSelected();
            }
            else
            {
                RestoreLauncherFocus();
            }
        }

        ShowGameSpinner();
    }

    // The embedded game has its own native keyboard focus. Return it to the launcher when that window goes away,
    // but do not steal focus if the user has switched to another application.
    private void RestoreLauncherFocus()
    {
        if (IsActive && GameTab.IsChecked == true)
        {
            GameTab.Focus();
        }
    }

    private void OnGameMuteChanged(object sender, RoutedEventArgs e)
    {
        bool muted = GameMuteButton.IsChecked == true;
        try
        {
            if (muted)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_paths.GameMuteFile)!);
                File.WriteAllText(_paths.GameMuteFile, "");
            }
            else
            {
                File.Delete(_paths.GameMuteFile);
            }
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            GameMuteButton.IsChecked = File.Exists(_paths.GameMuteFile);
            _log.Add($"Couldn't change game sound: {exception.Message}", LogKind.Warning);
        }

        Dispatcher.InvokeAsync(FocusGameIfSelected, DispatcherPriority.Input);
    }

    // The Record button writes the marker file, naming a new video, and the running game records until the file goes.
    private void OnGameRecordChanged(object sender, RoutedEventArgs e)
    {
        if (GameRecordButton.IsChecked == true)
        {
            StartRecording();
        }
        else
        {
            EndRecording();
        }

        Dispatcher.InvokeAsync(FocusGameIfSelected, DispatcherPriority.Input);
    }

    private void StartRecording()
    {
        GameRecordButton.IsChecked = false;
        if (_game is null || _paths.GameRecordFolder is null)
        {
            return;
        }

        if (!OnPath("ffmpeg.exe"))
        {
            _log.Add("Recording needs ffmpeg on the PATH. Install it with: winget install Gyan.FFmpeg", LogKind.Error);
            return;
        }

        string video;
        try
        {
            video = RecordVideo(File.Exists);
            Directory.CreateDirectory(Path.GetDirectoryName(video)!);
            Directory.CreateDirectory(Path.GetDirectoryName(_paths.GameRecordFile)!);
            // The video, its frame rate and its height (0 for the window's): what the game reads.
            File.WriteAllText(_paths.GameRecordFile, $"{video}\n{(RecordFpsBox.SelectedItem is int rate ? rate : 60)}\n{RecordHeight()}");
        }
        catch (Exception exception) when (IsFileError(exception) || exception is ArgumentException or NotSupportedException)
        {
            _log.Add($"Couldn't start recording: {exception.Message}", LogKind.Warning);
            return;
        }

        _recordingVideo = video;
        GameRecordButton.IsChecked = true;
        _recordWatch.Start();
        _log.Add($"Recording {video}", LogKind.Step);
    }

    // Takes the marker away, which the game finishes its video on. Also with no recording on, to clear a marker left behind.
    private void EndRecording()
    {
        _recordWatch.Stop();
        GameRecordButton.IsChecked = false;
        try
        {
            File.Delete(_paths.GameRecordFile);
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            _log.Add($"Couldn't stop recording: {exception.Message}", LogKind.Warning);
        }

        if (_recordingVideo is { } video)
        {
            _recordingVideo = null;
            _log.Add($"Recorded {video}", LogKind.Success);
        }
    }

    // The game deletes the marker when its video ends by itself, as it does when the game's window changes size.
    private void WatchRecording()
    {
        if (_recordingVideo is { } video && !File.Exists(_paths.GameRecordFile))
        {
            _recordingVideo = null;
            EndRecording();
            _log.Add($"The game ended the recording, as it does when its window changes size: {video}", LogKind.Warning);
        }
    }

    // Waits for a game that was told to stop recording to finish its video: killed before, it would leave a broken
    // file. The game keeps a second file beside the marker for as long as it has a video open.
    private async Task VideoSavedAsync(RunningProcess game)
    {
        string open = _paths.GameRecordFile + ".open";
        var limit = Stopwatch.StartNew();
        while (File.Exists(open) && !game.HasExited && limit.Elapsed < TimeSpan.FromSeconds(15))
        {
            await Task.Delay(50);
        }
    }

    // The video a recording started now would be saved as, from the Recorder tab.
    private string RecordVideo(Func<string, bool> exists) => RecorderOutput.File(
        RecorderOutput.Folder(RecordFolderBox.Text, _paths.Root, _paths.GameRecordFolder!),
        RecorderOutput.Name(RecordNameBox.Text, _paths.Profile.Name, DateTime.Now), exists);

    private int RecordHeight() => RecordHeightBox.SelectedIndex is >= 0 and var index ? RecorderOutput.Heights[index] : 0;

    private void ShowRecordPreview()
    {
        if (_paths.GameRecordFolder is null)
        {
            return;
        }

        try
        {
            RecordPreview.Foreground = this.ThemeBrush("SecondaryTextBrush");
            RecordPreview.Text = RecordVideo(_ => false);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            RecordPreview.Foreground = this.ThemeBrush("ErrorBrush");
            RecordPreview.Text = $"That folder can't be used: {exception.Message}";
        }
    }

    private void OnRecorderEdited(object sender, TextChangedEventArgs e)
    {
        if (!_showingRecorder && RecordPreview is not null)
        {
            ShowRecordPreview();
        }
    }

    // Saved as a field is left or the rate picked: a launcher that's killed never gets to save on closing.
    private void OnRecorderChanged(object sender, RoutedEventArgs e)
    {
        if (!_showingRecorder && IsLoaded)
        {
            SaveSettings();
        }
    }

    private void BrowseRecordFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Where to save recordings" };
        try
        {
            string current = RecordFolder();
            if (Directory.Exists(current))
            {
                dialog.InitialDirectory = current;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            // What is typed isn't a folder: the dialog opens where Windows puts it.
        }

        if (dialog.ShowDialog(this) == true)
        {
            // Inside the repo the path stays relative, so the setting reads the same wherever the repo is.
            string relative = Path.GetRelativePath(_paths.Root, dialog.FolderName);
            RecordFolderBox.Text = relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? dialog.FolderName : relative;
            SaveSettings();
        }
    }

    private void OpenRecordFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            string folder = RecordFolder();
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception exception) when (IsRunError(exception) || exception is ArgumentException or NotSupportedException)
        {
            _log.Add($"The folder didn't open: {exception.Message}", LogKind.Warning);
        }
    }

    private string RecordFolder() => RecorderOutput.Folder(RecordFolderBox.Text, _paths.Root, _paths.GameRecordFolder!);

    private static bool OnPath(string file) => (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Any(folder => File.Exists(Path.Combine(folder, file)));

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    private static bool IsFileError(Exception exception) => exception is IOException or UnauthorizedAccessException;

    // What a run reports when a file or a process it needs fails it.
    private static bool IsRunError(Exception exception) => IsFileError(exception) || exception is Win32Exception;

    private void AddExclusions(object sender, RoutedEventArgs e) => ChangeExclusionsAsync(add: true);

    private void RemoveExclusions(object sender, RoutedEventArgs e) => ChangeExclusionsAsync(add: false);

    private async void ChangeExclusionsAsync(bool add)
    {
        AddExclusionsButton.IsEnabled = RemoveExclusionsButton.IsEnabled = false;
        ShowExclusionResult("Waiting for the UAC prompt…", "SecondaryTextBrush");

        string[] folders = DefenderExclusions.Folders(_paths);
        string? error = await DefenderExclusions.ChangeAsync(folders, add);
        string done = add ? "Added Defender exclusions" : "Removed Defender exclusions";
        string text = error is null ? $"{done} for {folders.Length} folders." : $"Couldn't change the exclusions: {error}.";
        ShowExclusionResult(text, error is null ? "SuccessBrush" : "ErrorBrush");
        _log.Add(text, error is null ? LogKind.Success : LogKind.Error);

        AddExclusionsButton.IsEnabled = RemoveExclusionsButton.IsEnabled = true;
    }

    private void ShowExclusionResult(string text, string brush)
    {
        ExclusionResult.Foreground = this.ThemeBrush(brush);
        ExclusionResult.Text = text;
    }

    private void ShowSettings(LaunchSettings settings)
    {
        LaunchForm.Show(settings);
        StartBox.SelectedValue = ShownStart(settings.Start);
        CoverTaskbarBox.IsChecked = settings.CoverTaskbar;
        InfoFilter.IsChecked = settings.ShowLogInfo;
        WarningsFilter.IsChecked = settings.ShowLogWarnings;
        ErrorsFilter.IsChecked = settings.ShowLogErrors;
        ShowStartEnabled();
        _showingRecorder = true;
        RecordFolderBox.Text = settings.RecordFolder;
        RecordNameBox.Text = settings.RecordFileName;
        RecordHeightBox.ItemsSource = RecorderOutput.Heights.Select(RecorderOutput.HeightName).ToArray();
        RecordHeightBox.SelectedIndex = Array.IndexOf(RecorderOutput.Heights, RecorderOutput.Height(settings.RecordHeight));
        RecordFpsBox.ItemsSource = RecorderOutput.FrameRates;
        RecordFpsBox.SelectedItem = RecorderOutput.FrameRate(settings.RecordFramesPerSecond);
        _showingRecorder = false;
        ShowRecordPreview();
    }

    // The Play tab's form, with what the rest of the window holds.
    private LaunchSettings ReadSettings()
    {
        var settings = LaunchForm.Read();
        settings.Start = StartBox.SelectedValue is StartKind start ? start : StartKind.QuickStart;
        settings.CoverTaskbar = CoverTaskbarBox.IsChecked == true;
        settings.ShowLogInfo = InfoFilter.IsChecked == true;
        settings.ShowLogWarnings = WarningsFilter.IsChecked == true;
        settings.ShowLogErrors = ErrorsFilter.IsChecked == true;
        settings.SettingsTab = SettingsView?.ActiveTab ?? "";
        settings.RecordFolder = RecordFolderBox.Text.Trim();
        settings.RecordFileName = RecordNameBox.Text.Trim();
        settings.RecordFramesPerSecond = RecordFpsBox.SelectedItem is int rate ? rate : 60;
        settings.RecordHeight = RecordHeight();
        return settings;
    }

    // Picking a configuration fills the fields it sets; its arguments are added at launch.
    private void OnConfigurationPicked(LaunchConfiguration configuration) => ShowSettings(configuration.ApplyTo(ReadSettings()));

    private void SaveSettings()
    {
        if (_background)
        {
            return;
        }

        try
        {
            ReadSettings().Save(_paths.SettingsFile);
        }
        catch (Exception e) when (IsFileError(e))
        {
            _log.Add($"Couldn't save settings: {e.Message}", LogKind.Warning);
        }
    }

    // Loading the latest save decides the start itself.
    private void ShowStartEnabled() => StartBox.IsEnabled = LaunchForm.Mode != LaunchMode.LoadSave;

    // The saved start if the game offers it, else the first it does. Starts it doesn't offer are shown disabled.
    private StartKind ShownStart(StartKind saved)
    {
        if (_paths.Profile.Starts is not { } starts)
        {
            return saved;
        }

        NormalStart.IsEnabled = starts.Has(StartKind.Normal);
        QuickStart.IsEnabled = starts.Has(StartKind.QuickStart);
        QuickloadStart.IsEnabled = starts.Has(StartKind.Quickload);
        StartKind[] order = [saved, StartKind.QuickStart, StartKind.Quickload, StartKind.Normal];
        return order.FirstOrDefault(starts.Has, saved);
    }

    private void Play(object sender, RoutedEventArgs e) => StartPlay();

    // Each press of Play starts a fresh log. Restarts the game asks for keep it. True once the game's window shows.
    private Task<bool> StartPlay()
    {
        if (_busy)
        {
            return Task.FromResult(false);
        }

        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _log.Restart();
        if (LaunchForm.EmbedsGame)
        {
            GameTab.IsChecked = true;
        }
        PlayAsync(started: started);
        return started.Task;
    }

    // Build only: the steps Run would take, with a fresh log, and no game started after them. True when it built.
    private Task<bool> StartBuild()
    {
        if (_busy)
        {
            return Task.FromResult(false);
        }

        // A running game keeps its log.
        if (_game is null)
        {
            _log.Restart();
        }
        return BuildOnlyAsync();
    }

    // Saves the settings, as each Play and Build does, and shows the launcher busy. Returns the settings to run with.
    private LaunchSettings BeginRun()
    {
        var settings = ReadSettings();
        SaveSettings();
        _stopRequested = false;
        SetBusy(true, "Checking what changed");
        return settings;
    }

    // The status a run ends on: Stopped if Stop was pressed, else status.
    private string StatusUnlessStopped(string status) => _stopRequested ? "Stopped" : status;

    // Stops the launcher's game, then games left running from the game's bin folder, such as one an earlier launcher
    // started.
    private async Task StopGamesAsync()
    {
        await StopGameAsync();
        if (_background)
        {
            return;
        }

        string binFolder = Path.Combine(_paths.GameFolder, "bin");
        foreach (int id in await Task.Run(() => RunningProcess.KillStrays(_paths.Profile.ResolvedExeName + ".exe", binFolder)))
        {
            _log.Add($"Stopped a game that was still running (process {id})", LogKind.Warning);
        }
    }

    // The usual slot, or the restart slot while a game runs from the usual one and holds its DLLs, as hot reload's does.
    private async Task<RepoPaths> FreeSlotAsync(string configuration)
    {
        string usualFolder = (_paths with { RestartSlot = false }).OutputFolder(configuration);
        if (!await Task.Run(() => RunningProcess.RunsFrom(_paths.Profile.ResolvedExeName + ".exe", usualFolder)))
        {
            return _paths with { RestartSlot = false };
        }

        _log.Add("A game runs from the usual build, so this one builds in the restart slot", LogKind.Step);
        return _paths with { RestartSlot = true };
    }

    private async Task<bool> BuildOnlyAsync()
    {
        var settings = BeginRun();
        // Hot reload builds nothing ahead of dotnet watch, so the build is Run's, in the configuration the mode uses.
        settings.Release = settings.Configuration == "Release";
        settings.Mode = LaunchMode.Run;

        bool built = false;
        try
        {
            // A running game holds only its copy of the build, so it's left running.
            built = await PrepareGameAsync(settings, await FreeSlotAsync(settings.Configuration), null, buildOnly: true) is not null;
        }
        catch (Exception exception) when (IsRunError(exception))
        {
            _log.Add($"Couldn't build: {exception.Message}", LogKind.Error);
        }
        finally
        {
            string status = built ? _game is null ? "Built" : "Built. Play again to run it" : "Build failed";
            SetBusy(false, StatusUnlessStopped(status), failed: !built && !_stopRequested);
        }

        return built && !_stopRequested;
    }

    private void OnRestartRequested(string statusFile, bool load)
    {
        if (_game is not { } game || !Reports(game, statusFile))
        {
            return;
        }

        if (_busy)
        {
            if (_restartingGame != game)
            {
                SetRestartStatus(game, "canceled");
            }
            return;
        }

        _log.Add(load ? "Restart requested by the game (resume)" : "Restart requested by the game (new world)", LogKind.Step);
        PlayAsync(game, load);
    }

    // Starts the game, or with current, restarts it: the new build is made while current runs, which then saves (when
    // load) and is replaced. started, when given, gets whether the game's window showed.
    private async void PlayAsync(RunningProcess? current = null, bool load = false, TaskCompletionSource<bool>? started = null)
    {
        if (_busy)
        {
            return;
        }

        var settings = BeginRun();
        settings.LoadOverride = current is null ? null : load;
        // Only hot reload's game holds a build's own files, so only it needs the other slot.
        var paths = _paths with { RestartSlot = current is not null && !_gameInRestartSlot && (_gameWatches || settings.Watches) };
        _restartingGame = current;

        bool replacing = false;
        try
        {
            if (current is null)
            {
                await StopGamesAsync();
                paths = await FreeSlotAsync(settings.Configuration);
            }
            else
            {
                SetRestartStatus(current, "Checking what changed…");
            }

            if (await PrepareGameAsync(settings, paths, current) is not { } next || _stopRequested)
            {
                return;
            }

            if (!settings.Watches)
            {
                next = next with { Game = await CopyForRunAsync(next, settings.Configuration) };
                if (_stopRequested)
                {
                    return;
                }
            }

            if (current is not null)
            {
                if ((load && !await SaveForRestartAsync(current)) || _stopRequested)
                {
                    return;
                }

                SetRestartStatus(current, "Starting the new build…");
                SetCanStop(false);
                await StopGameAsync();
            }

            _restartingGame = null;
            string? saveFolder = load ? current?.Command.Environment[_paths.Restart.SavesVariable] : null;
            await RunGameAsync(next, settings, saveFolder, started);
            replacing = true;
        }
        catch (Exception exception) when (IsRunError(exception))
        {
            _log.Add($"Couldn't {(current is null ? "start" : "restart")} the game: {exception.Message}", LogKind.Error);
        }
        finally
        {
            if (!replacing)
            {
                _restartingGame = null;
                if (current is not null && !current.HasExited)
                {
                    SetRestartStatus(current, _stopRequested ? "canceled" : "failed");
                }
                SetBusy(false, StatusUnlessStopped(current is null ? "Start failed" : "Restart failed"), failed: !_stopRequested);
                if (!_stopRequested)
                {
                    ShowGameError();
                }
            }
            // Does nothing once the window has shown. Otherwise the game didn't start.
            started?.TrySetResult(false);
        }
    }

    // Plans and builds. Null when the build failed or Stop was pressed.
    private async Task<PreparedGame?> PrepareGameAsync(LaunchSettings settings, RepoPaths paths, RunningProcess? current, bool buildOnly = false)
    {
        var (plan, planPaths) = await PlanAsync(settings, paths, current);
        if (_stopRequested)
        {
            return null;
        }

        _log.Add("");
        _log.Add(plan.Summary, LogKind.Step);
        SetBusy(true, plan.Build.Count == 0 && !buildOnly ? "Starting" : "Building");

        var buildTime = Stopwatch.StartNew();
        if (!await BuildAsync(plan, current))
        {
            return null;
        }

        double buildSeconds = buildTime.Elapsed.TotalSeconds;
        if (plan.Build.Count > 0)
        {
            _log.Add($"Built in {buildSeconds:0.0} s", LogKind.Success);
        }

        if (settings.ForceFullBuild)
        {
            LaunchForm.ClearForceFullBuild();
            SaveSettings();
        }

        return new PreparedGame(plan, buildSeconds, planPaths, plan.Game);
    }

    // Copies the build to a run folder no game is using. Returns the command that starts the game there.
    private Task<Command> CopyForRunAsync(PreparedGame next, string configuration) => Task.Run(() =>
    {
        string exe = Path.GetFileName(next.Game.FileName);
        for (int copy = 0; copy < 2; copy++)
        {
            string folder = next.Paths.RunFolder(configuration, copy);
            if (!RunningProcess.RunsFrom(exe, folder))
            {
                RunCopy.Update(next.Paths.OutputFolder(configuration), folder);
                return next.Game with { FileName = Path.Combine(folder, exe) };
            }
        }

        throw new IOException("Games are running from both run folders. Close one and try again.");
    });

    // The plan for paths. A restart that may reuse the running game's slot does, when that slot needs no build.
    private Task<(LaunchPlan Plan, RepoPaths Paths)> PlanAsync(LaunchSettings settings, RepoPaths paths, RunningProcess? current)
    {
        string configuration = settings.Configuration;
        bool mayReuseCurrent = current is not null && !_gameWatches && !settings.Watches && !settings.ForceFullBuild;
        bool currentSlot = _gameInRestartSlot;
        return Task.Run(async () =>
        {
            // The stamp runs git, and the plan below reads every source file, so they run side by side. Awaited rather
            // than read with .Result, so a failure reaches the caller as itself.
            var stampTask = Task.Run(() => BuildStamp.Compute(paths));
            var sources = Task.Run(() => LaunchPlan.Sources(paths, configuration));
            string stamp = await stampTask;
            if (mayReuseCurrent)
            {
                var active = paths with { RestartSlot = currentSlot };
                var reuse = CreatePlan(active, active == paths ? await sources : LaunchPlan.Sources(active, configuration));
                if (reuse.Build.Count == 0)
                {
                    return (reuse, active);
                }
            }

            return (CreatePlan(paths, await sources), paths);

            LaunchPlan CreatePlan(RepoPaths slot, SourceState slotSources) => LaunchPlan.Create(settings, slot, new LaunchState(
                stamp,
                BuildStamp.Read(slot.BuildStampFile(configuration)),
                BuildStamp.Read(slot.RestoreStampFile),
                slot.MissingContent(configuration),
                slotSources), restarting: current is not null);
        });
    }

    // Runs the plan's build, then its full build if the fast one failed. A restart shows each step in the game.
    private async Task<bool> BuildAsync(LaunchPlan plan, RunningProcess? current)
    {
        Action<string>? showStep = current is null ? null : label => SetRestartStatus(current, $"{label}…");
        bool built = await RunStepsAsync(plan.Build, plan, showStep);
        if (!built && !_stopRequested && plan.Fallback.Count > 0)
        {
            _log.Add("Fast build failed, trying a full build", LogKind.Warning);
            built = await RunStepsAsync(plan.Fallback, plan, showStep);
        }
        return built;
    }

    private async Task<bool> SaveForRestartAsync(RunningProcess current)
    {
        var save = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _restartSave = save;
        try
        {
            if (current.HasExited || !SetRestartStatus(current, "save"))
            {
                return false;
            }
            bool saved = await save.Task.WaitAsync(TimeSpan.FromSeconds(15));
            if (!saved && !_stopRequested)
            {
                _log.Add("Restart canceled because the current game could not be saved", LogKind.Error);
            }
            return saved;
        }
        catch (TimeoutException)
        {
            _log.Add("Timed out waiting for the current game to save", LogKind.Error);
            return false;
        }
        finally
        {
            _restartSave = null;
        }
    }

    // Whether game is the run that reports through statusFile, so a line from an older run doesn't act on a newer one.
    private bool Reports(RunningProcess? game, string statusFile) =>
        game?.Command.Environment[_paths.Restart.StatusVariable] == statusFile;

    private bool SetRestartStatus(RunningProcess game, string status)
    {
        try
        {
            File.WriteAllText(game.Command.Environment[_paths.Restart.StatusVariable]!, status);
            return true;
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            _log.Add($"Couldn't report restart progress: {exception.Message}", LogKind.Warning);
            return false;
        }
    }

    private async Task RunGameAsync(PreparedGame next, LaunchSettings settings, string? saveFolder, TaskCompletionSource<bool>? started)
    {
        bool watches = settings.Watches;
        var (command, embedded) = await EmbedAsync(next.Game);
        string statusFile = Path.Combine(_paths.GameFolder, "obj", $"restart-{Guid.NewGuid():N}.status");
        Directory.CreateDirectory(Path.GetDirectoryName(statusFile)!);
        command = command with
        {
            Environment = new Dictionary<string, string?>(command.Environment)
            {
                [_paths.Restart.StatusVariable] = statusFile,
                [_paths.Restart.SavesVariable] = saveFolder ?? next.Paths.SaveFolder(settings.Configuration),
                [TaskbarGroup.Variable] = TaskbarGroup.Id(_paths.Profile),
            },
        };
        _log.Add($"> {command}", LogKind.Step);
        int reportedError = 0;
        RunningProcess game;
        try
        {
            var clock = Stopwatch.StartNew();
            game = RunningProcess.Start(command, line =>
            {
                if (_log.AddOutput(line, watches ? $"[{clock.Elapsed.TotalSeconds,5:0.0}s] " : "") == LogKind.Error)
                {
                    // dotnet watch can stay alive after a build or its game has failed, so its errors show at once.
                    if (watches)
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            if (!_busy && !_stopRequested && Reports(_game, statusFile))
                            {
                                ShowGameError();
                            }
                        });
                    }
                    else
                    {
                        Volatile.Write(ref reportedError, 1);
                    }
                }
                OnGameLine(line, statusFile);
            });
        }
        catch (Win32Exception exception)
        {
            _log.Add($"Couldn't start {command.FileName}: {exception.Message}", LogKind.Error);
            SetBusy(false, "Start failed", failed: true);
            ShowGameError();
            return;
        }

        _game = game;
        _gameWatches = watches;
        _gameWindowShown = false;
        _gameView.Start();
        _gameInRestartSlot = next.Paths.RestartSlot;
        SetBusy(false, watches ? "Hot reload running. Stop ends dotnet watch and the game." : "Game running");

        // dotnet watch starts the game as its own child, so only a direct run can be timed to its window.
        double? windowSeconds = watches ? null
            : await game.WaitForWindowAsync(TimeSpan.FromSeconds(60), embedded ? () => GameHost.HasGame : null);
        if (windowSeconds is { } elapsed)
        {
            _log.Add($"Window after {elapsed:0.0} s (build {next.BuildSeconds:0.0} s, total {next.BuildSeconds + elapsed:0.0} s)", LogKind.Success);
        }
        // dotnet watch's game can't be waited for, so a hot reload start counts once watch runs.
        started?.TrySetResult(watches || windowSeconds.HasValue);

        int code = await game.WaitAsync();
        if (_restartingGame == game)
        {
            _restartSave?.TrySetResult(false);
        }
        try
        {
            File.Delete(statusFile);
        }
        catch (Exception exception) when (IsFileError(exception))
        {
        }
        bool openedWindow = windowSeconds.HasValue || (_game == game && _gameWindowShown);
        bool failed = GameExit.Failed(code, watches, openedWindow, reportedError: Volatile.Read(ref reportedError) != 0);
        string exitMessage = $"{(watches ? "dotnet watch" : "Game")} exited with code {code}";
        _log.Add(exitMessage, failed ? LogKind.Error : LogKind.Step);
        if (_game == game)
        {
            _game = null;
            SetBusy(_busy, _busy ? StatusText.Text : failed ? exitMessage : "Ready", failed: !_busy && !_stopRequested && failed);
            if (!_busy && !_stopRequested && failed)
            {
                ShowGameError();
            }
        }
    }

    // With Play in launcher on, the game opens its window inside the Game tab's host, which must be on screen to have
    // a handle to give. Returns the command, with that handle when it is embedded.
    private async Task<(Command Command, bool Embedded)> EmbedAsync(Command command)
    {
        if (!LaunchForm.EmbedsGame)
        {
            return (command, false);
        }

        if (GameHost.Container == IntPtr.Zero)
        {
            GameTab.IsChecked = true;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        }
        return GameHost.Container == IntPtr.Zero
            ? (command, false)
            : (command with { Arguments = [.. command.Arguments, "--parent-window", GameHost.Container.ToString()] }, true);
    }

    // Acts on the restart requests and save results in a line of the game's output. Called on a pool thread.
    private void OnGameLine(string line, string statusFile)
    {
        if (_paths.Restart.Parse(line) is { } load)
        {
            Dispatcher.InvokeAsync(() => OnRestartRequested(statusFile, load));
        }
        if (_paths.Restart.ParseSaveResult(line) is { } saved)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (Reports(_restartingGame, statusFile))
                {
                    _restartSave?.TrySetResult(saved);
                }
            });
        }
    }

    // Runs the steps in order. False when one fails or Stop was pressed.
    private async Task<bool> RunStepsAsync(IReadOnlyList<Command> steps, LaunchPlan? plan, Action<string>? showStep = null)
    {
        foreach (var step in steps)
        {
            if (_stopRequested)
            {
                return false;
            }
            showStep?.Invoke(step.Label);
            _log.Add($"{step.Label}: {step}", LogKind.Step);
            RunningProcess running;
            try
            {
                // A quiet step still shows warnings, such as MSBuild retrying a copy onto a locked DLL.
                running = RunningProcess.Start(step, line =>
                {
                    if (!step.Quiet || LogLine.Classify(line) == LogKind.Warning)
                    {
                        _log.AddOutput(line);
                    }
                });
            }
            catch (Win32Exception exception)
            {
                _log.Add($"Couldn't start {step.FileName}: {exception.Message}", LogKind.Error);
                return false;
            }

            _step = running;
            var time = Stopwatch.StartNew();
            int code = await running.WaitAsync();
            _step = null;
            if (_stopRequested)
            {
                _log.Add("Stopped", LogKind.Warning);
                return false;
            }

            _log.Add($"  {time.Elapsed.TotalSeconds:0.0} s", LogKind.Step);

            if (code != 0)
            {
                _log.Add($"{step.Label} failed with code {code}", step.Quiet ? LogKind.Warning : LogKind.Error);
                return false;
            }

            if (step.WritesStamp && plan is not null)
            {
                BuildStamp.Write(plan.StampFile, plan.Stamp);
            }

            foreach (var (file, stamp) in step.SourceStamps ?? new Dictionary<string, string>())
            {
                BuildStamp.Write(file, stamp);
            }
        }

        return true;
    }

    private async void BuildExe(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        _stopRequested = false;
        SetBusy(true, "Publishing");
        _log.Add("");
        _log.Add("Build exe", LogKind.Step);

        string status;
        try
        {
            status = await BuildExeAsync();
        }
        catch (Exception exception) when (IsRunError(exception))
        {
            _log.Add($"Couldn't build the exe: {exception.Message}", LogKind.Error);
            status = "Build exe failed";
        }

        SetBusy(false, status, failed: status is not ("Exe built" or "Stopped"));
    }

    // Publishes, smoke tests and zips. Returns the status to end on.
    private async Task<string> BuildExeAsync()
    {
        var plan = PublishPlan.Create(_paths, DateTime.Now, await CommitNameAsync());
        try
        {
            if (Directory.Exists(_paths.PublishFolder))
            {
                Directory.Delete(_paths.PublishFolder, recursive: true);
            }
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            _log.Add($"Couldn't clear {_paths.PublishFolder}. Is the published game running? {exception.Message}", LogKind.Error);
            return "Build exe failed";
        }

        var time = Stopwatch.StartNew();
        if (!await RunStepsAsync([plan.Publish], null))
        {
            return StatusUnlessStopped("Build exe failed");
        }

        _log.Add($"Published in {time.Elapsed.TotalSeconds:0.0} s", LogKind.Success);

        SetBusy(true, "Smoke test");
        if (!await SmokeTestAsync(plan.SmokeTest))
        {
            return StatusUnlessStopped("Smoke test failed");
        }

        SetBusy(true, "Zipping");
        await Task.Run(() =>
        {
            File.Delete(plan.ZipPath);
            ZipFile.CreateFromDirectory(_paths.PublishFolder, plan.ZipPath, CompressionLevel.Optimal, includeBaseDirectory: true);
        });
        double megabytes = new FileInfo(plan.ZipPath).Length / (1024.0 * 1024.0);
        _log.Add($"Built {plan.ZipPath} ({megabytes:0} MB) in {time.Elapsed.TotalSeconds:0.0} s", LogKind.Success);
        return "Exe built";
    }

    // The commit the build is from, marked dirty when there are uncommitted changes.
    private Task<string> CommitNameAsync() => Task.Run(() =>
    {
        string hash = BuildStamp.Git(_paths.Root, "rev-parse", "--short", "HEAD").Trim();
        bool dirty = BuildStamp.Git(_paths.Root, "status", "--porcelain").Trim().Length > 0;
        return (hash == "" ? "nogit" : hash) + (dirty ? "-dirty" : "");
    });

    // One hidden frame from the published exe. It must exit 0 within two minutes.
    private async Task<bool> SmokeTestAsync(Command command)
    {
        _log.Add($"{command.Label}: {command}", LogKind.Step);
        var running = RunningProcess.Start(command, line => _log.AddOutput(line));
        _step = running;
        var wait = running.WaitAsync();
        bool finished = await Task.WhenAny(wait, Task.Delay(TimeSpan.FromMinutes(2))) == wait;
        _step = null;
        if (!finished)
        {
            running.Kill();
            _log.Add("Smoke test took over two minutes", LogKind.Error);
            return false;
        }

        if (_stopRequested)
        {
            return false;
        }

        if (wait.Result != 0)
        {
            _log.Add($"Smoke test failed with code {wait.Result}", LogKind.Error);
            return false;
        }

        _log.Add("Smoke test passed", LogKind.Success);
        return true;
    }

    // § toggles Play and Stop. Text boxes take typed characters first, so § still types in them.
    private void OnTextInput(object sender, TextCompositionEventArgs e)
    {
        if (e.Text == "§")
        {
            e.Handled = true;
            TogglePlay();
        }
    }

    // Ctrl+Tab goes from the Game tab to Play, and from any other tab to Game.
    private void SwitchTab()
    {
        if (GameTab.IsChecked == true)
        {
            PlayTab.IsChecked = true;
        }
        else
        {
            GameTab.IsChecked = true;
        }
    }

    private void TogglePlay()
    {
        if (_canStop)
        {
            Stop(this, new RoutedEventArgs());
        }
        else if (PlayButton.IsEnabled)
        {
            StartPlay();
        }
    }

    private async void Stop(object sender, RoutedEventArgs e) => await StopAsync();

    // The footer's one button: Build while nothing runs, Stop while a build, start or game does.
    private void BuildOrStop(object sender, RoutedEventArgs e)
    {
        if (_busy || _game is not null)
        {
            Stop(sender, e);
        }
        else
        {
            StartBuild();
        }
    }

    private async Task StopAsync()
    {
        _stopRequested = true;
        bool cancelRestart = _restartingGame is not null;
        _restartSave?.TrySetResult(false);
        var step = _step;
        if (step is not null)
        {
            await Task.Run(step.Kill);
        }

        if (!cancelRestart)
        {
            await StopGameAsync();
        }
    }

    private async Task StopGameAsync()
    {
        var game = _game;
        bool recording = _recordingVideo is not null;
        _game = null;
        SetCanStop(_busy);
        if (game is not null)
        {
            // The view clears at once; the kill can take a moment.
            GameHost.Visibility = Visibility.Hidden;
            RestoreLauncherFocus();
            if (recording)
            {
                await VideoSavedAsync(game);
            }

            await Task.Run(game.Kill);
            if (!_busy)
            {
                SetBusy(false, "Stopped");
            }
            ShowGameSpinner();
        }
    }

    // The Game tab's spinner shows while a game it will hold is building or starting. dotnet watch starts a new game
    // after each rebuild, so while it runs a missing window means one is on its way.
    private void ShowGameSpinner()
    {
        bool starting = _game is not null && (_gameWatches || !_gameWindowShown);
        _spinner.Show(LaunchForm.EmbedsGame && (_busy || starting) && !GameHost.HasGame);
    }

    // The title bar's Play/Stop switch fills Play while a game builds, starts or runs, and Stop while none does. The
    // footer's Build button turns into Stop then.
    private void ShowGamePlaying()
    {
        bool playing = _busy || _game is not null;
        GamePlayButton.Tag = playing;
        GameStopButton.Tag = !playing;
        BuildButton.Content = playing ? "Stop" : "Build";
        BuildButton.ToolTip = playing ? "Stop the build or the game (§)" : BuildToolTip;
        BuildButton.IsEnabled = playing ? _canStop : true;
        // A game that ends finishes its video by itself.
        GameRecordButton.IsEnabled = _game is not null;
        if (_game is null && _recordingVideo is not null)
        {
            EndRecording();
        }
    }

    private const string BuildToolTip = "Build what changed, as Run would, without starting the game.";

    private void SetCanStop(bool canStop)
    {
        _canStop = canStop;
        GameStopButton.IsEnabled = canStop;
        ShowGamePlaying();
    }

    private void SetBusy(bool busy, string status, bool failed = false)
    {
        _busy = busy;
        StatusText.Text = status;
        PlayButton.IsEnabled = !busy;
        BuildExeButton.IsEnabled = !busy;
        RunExeButton.IsEnabled = !busy;
        ShowGameSpinner();
        SetCanStop(busy || _game is not null);
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
        Progress.IsIndeterminate = busy;
        _taskbar.Show(busy, _game is not null, failed, status);
    }

    // Leaves the Game tab for the log, with its errors shown.
    private void ShowGameError()
    {
        if (GameTab.IsChecked != true)
        {
            return;
        }

        PlayTab.IsChecked = true;
        _log.ShowErrors();
    }

    private void ClearLog(object sender, RoutedEventArgs e) => _log.Clear();

    private void OpenLogs(object sender, RoutedEventArgs e) => OpenFolder(_paths.Logs);

    private void OpenDist(object sender, RoutedEventArgs e) => OpenFolder(_paths.Dist);

    // The published exe, started on its own: it outlives the launcher and its output isn't logged, as for a player.
    private void RunExe(object sender, RoutedEventArgs e)
    {
        string exe = _paths.PublishedExe;
        if (!File.Exists(exe))
        {
            _log.Add($"There's no {exe} yet. Build exe makes it.", LogKind.Error);
            return;
        }

        _log.Add($"Run exe: {exe}", LogKind.Step);
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = _paths.PublishFolder });
    }

    private static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        SaveSettings();
        SettingsView.Flush();
        _stopRequested = true;
        if (_restartingGame is { } current)
        {
            SetRestartStatus(current, "canceled");
        }
        _step?.Kill();
        EndRecording();

        // A plain game keeps running. dotnet watch has no window of its own, so it would be left with no way to stop it.
        if (_gameWatches)
        {
            _game?.Kill();
        }

        base.OnClosing(e);
    }
}
