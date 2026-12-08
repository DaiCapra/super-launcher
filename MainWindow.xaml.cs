using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Super.Launcher;

public partial class MainWindow : Window
{
    private const int MaxLogLines = 3000;
    private const int MaxLinesPerFlush = 400;
    private const int MaxLineLength = 4000;
    private readonly RepoPaths _paths;
    private readonly string[] _graphicsProfiles;
    private readonly string[] _configurations;
    private bool _showingSettings;
    private bool _keepLauncherFocus;
    private readonly ConcurrentQueue<LogLine> _pending = new();
    private readonly Queue<(LogKind Kind, Paragraph Block)> _logHistory = new();

    // How many of the log's lines are warnings and errors. The rest are info.
    private int _warningLines;
    private int _errorLines;
    private readonly DispatcherTimer _flush;
    private readonly MaximizedBounds _maximizedBounds;
    private readonly DispatcherTimer _gameView;
    private readonly DispatcherTimer _loadingTimer;
    private readonly Stopwatch _loadingTime = new();
    private readonly GameShortcut? _gameShortcut;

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
    private bool _lockHintShown;

    // Set by --background, for tests that drive the launcher while someone uses the desktop: the window opens off
    // screen without taking focus or a taskbar button, the game it holds never gets the keyboard, settings aren't
    // saved, and games it didn't start are left alone.
    private readonly bool _background;

    // Where the log also goes while a Play or Build sent from outside runs (see RemoteControl).
    private Action<string>? _remoteLog;

    public MainWindow(RepoPaths paths, bool background = false)
    {
        _paths = paths;
        _background = background;
        InitializeComponent();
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
                ["play"] = () => Play(this, new RoutedEventArgs()),
                ["stop"] = () => Stop(this, new RoutedEventArgs()),
                ["build"] = () => BuildOnly(this, new RoutedEventArgs()),
            }, command => AddLine($"Unknown command: {command}", LogKind.Warning));
        }

        if (!background)
        {
            // A background launcher is driven over standard input, and leaves the pipe to the one on screen.
            // The pipe goes with the process, which ends when this window closes.
            RemoteControl.Listen(RemoteControl.PipeName(paths.Root),
                (command, write) => Dispatcher.InvokeAsync(() => RunCommandAsync(command, write)).Task.Unwrap(), CancellationToken.None);
            _gameShortcut = new GameShortcut(this,
                () => GameTab.IsChecked == true && GameHost.HasGame && StopButton.IsEnabled,
                () => Stop(this, new RoutedEventArgs()));
            Closed += (_, _) => _gameShortcut.Dispose();
        }
        // A game that showed while the launcher was behind another app didn't get the keyboard then, so it gets it
        // when the launcher comes back. After WPF has restored its own focus, which activation does first.
        Activated += (_, _) => Dispatcher.InvokeAsync(FocusGameIfSelected, DispatcherPriority.Input);
        Title = $"{paths.Profile.Name} Launcher";
        TitleText.Text = Title;
        BuildExeButton.ToolTip = $"Publish a self-contained Release build to dist/{paths.Profile.Name}, smoke test it and zip it.";
        _graphicsProfiles = ["", .. paths.Profile.GraphicsProfiles];
        GraphicsBox.ItemsSource = _graphicsProfiles.Select(profile => profile == "" ? "(game default)" : profile).ToList();
        _configurations = ["", .. paths.Profile.Configurations.Select(configuration => configuration.Name)];
        ConfigurationBox.ItemsSource = _configurations.Select(name => name == "" ? "(none)" : name).ToList();
        if (paths.Profile.Configurations.Length == 0)
        {
            ConfigurationLabel.Visibility = Visibility.Collapsed;
            ConfigurationBox.Visibility = Visibility.Collapsed;
        }
        var saved = LaunchSettings.Load(paths.SettingsFile);
        ShowSettings(saved);
        if (paths.Profile.Settings is { Tabs.Length: > 0 } settingsProfile)
        {
            SettingsTab.Visibility = Visibility.Visible;
            SettingsView.Load(paths.Root, settingsProfile, saved.SettingsTab);
            SettingsView.TabChanged += SaveSettings;
            SettingsView.Files!.Failed += message => AddLine(message, LogKind.Warning);
        }
        ExclusionFolderList.ItemsSource = DefenderExclusions.Folders(paths);
        if (paths.Profile.Starts is null)
        {
            StartBox.Visibility = Visibility.Collapsed;
        }

        // Output arrives on pool threads; it's added to the list in batches so a chatty build doesn't flood the UI.
        _flush = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => FlushLog(), Dispatcher);
        _flush.Start();

        _maximizedBounds = new MaximizedBounds(this, () => CoverTaskbarBox.IsChecked == true);
        KeyMenuBlock.Install(this);
        // Windows doesn't say when a window shows inside a hidden one, so the game's window is looked for this often.
        _gameView = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Normal, (_, _) => ShowGameView(), Dispatcher);
        _loadingTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background,
            (_, _) => UpdateLoadingTime(), Dispatcher);
        _loadingTimer.Stop();
        AddLine($"{paths.Profile.Name}: {paths.Root}", LogKind.Step);
    }

    private Dictionary<string, Action> TabCommands() => new()
    {
        ["tab play"] = () => PlayTab.IsChecked = true,
        ["tab game"] = () => GameTab.IsChecked = true,
        ["tab options"] = () => OptionsTab.IsChecked = true,
        ["tab settings"] = () => SettingsTab.IsChecked = true,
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
                if (_busy || _remoteLog is not null)
                {
                    write($"Busy: {StatusText.Text}");
                    return RemoteControl.Failed;
                }

                _remoteLog = write;
                try
                {
                    bool worked = await (command == "play" ? StartPlay() : StartBuild());
                    write(StatusText.Text);
                    return worked ? RemoteControl.Worked : RemoteControl.Failed;
                }
                finally
                {
                    _remoteLog = null;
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
        if (PlayView is null || OptionsView is null || GameView is null || SettingsView is null)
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
        SettingsView.Visibility = Shown(settings);
        if (settings)
        {
            SettingsView.UpdateLayout();
            SettingsView.Shown();
        }
        Footer.Visibility = Shown(!game);
        GameStatusText.Visibility = Shown(game);
        if (game)
        {
            Dispatcher.InvokeAsync(FocusGameIfSelected, DispatcherPriority.Input);
        }
        else
        {
            _keepLauncherFocus = false;
        }
    }

    private void FocusGameIfSelected()
    {
        if (GameTab.IsChecked == true && !_keepLauncherFocus)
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

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    private void AddExclusions(object sender, RoutedEventArgs e) => ChangeExclusionsAsync(add: true);

    private void RemoveExclusions(object sender, RoutedEventArgs e) => ChangeExclusionsAsync(add: false);

    private async void ChangeExclusionsAsync(bool add)
    {
        AddExclusionsButton.IsEnabled = false;
        RemoveExclusionsButton.IsEnabled = false;
        ExclusionResult.Foreground = (Brush)FindResource("SecondaryTextBrush");
        ExclusionResult.Text = "Waiting for the UAC prompt…";

        string[] folders = DefenderExclusions.Folders(_paths);
        string? error = await DefenderExclusions.ChangeAsync(folders, add);
        string done = add ? "Added Defender exclusions" : "Removed Defender exclusions";
        string text = error is null ? $"{done} for {folders.Length} folders." : $"Couldn't change the exclusions: {error}.";
        ExclusionResult.Foreground = (Brush)FindResource(error is null ? "SuccessBrush" : "ErrorBrush");
        ExclusionResult.Text = text;
        AddLine(text, error is null ? LogKind.Success : LogKind.Error);

        AddExclusionsButton.IsEnabled = true;
        RemoveExclusionsButton.IsEnabled = true;
    }

    private void ShowSettings(LaunchSettings settings)
    {
        _showingSettings = true;
        ConfigurationBox.SelectedIndex = Math.Max(0, Array.IndexOf(_configurations, settings.ConfigurationName));
        ShowConfigurationTip();
        _showingSettings = false;
        RunMode.IsChecked = settings.Mode == LaunchMode.Run;
        HotReloadMode.IsChecked = settings.Mode == LaunchMode.HotReload;
        LoadSaveMode.IsChecked = settings.Mode == LaunchMode.LoadSave;
        StartBox.SelectedValue = ShownStart(settings.Start);
        ReleaseBox.IsChecked = settings.Release;
        ForceFullBox.IsChecked = settings.ForceFullBuild;
        TieredJitBox.IsChecked = settings.TieredJit;
        EmbedBox.IsChecked = settings.EmbedGame;
        CoverTaskbarBox.IsChecked = settings.CoverTaskbar;
        SeedBox.Text = settings.Seed;
        GraphicsBox.SelectedIndex = Math.Max(0, Array.IndexOf(_graphicsProfiles, settings.Graphics));
        DebugBox.Text = settings.DebugChannels;
        ExtraArgsBox.Text = settings.ExtraArgs;
        InfoFilter.IsChecked = settings.ShowLogInfo;
        WarningsFilter.IsChecked = settings.ShowLogWarnings;
        ErrorsFilter.IsChecked = settings.ShowLogErrors;
        OnModeChanged(this, new RoutedEventArgs());
    }

    private LaunchSettings ReadSettings() => new()
    {
        Mode = HotReloadMode.IsChecked == true ? LaunchMode.HotReload
            : LoadSaveMode.IsChecked == true ? LaunchMode.LoadSave
            : LaunchMode.Run,
        Start = StartBox.SelectedValue is StartKind start ? start : StartKind.QuickStart,
        Release = ReleaseBox.IsChecked == true,
        ForceFullBuild = ForceFullBox.IsChecked == true,
        TieredJit = TieredJitBox.IsChecked == true,
        EmbedGame = EmbedBox.IsChecked == true,
        CoverTaskbar = CoverTaskbarBox.IsChecked == true,
        Seed = SeedBox.Text,
        Graphics = _graphicsProfiles[Math.Max(0, GraphicsBox.SelectedIndex)],
        DebugChannels = DebugBox.Text,
        ExtraArgs = ExtraArgsBox.Text,
        ShowLogInfo = InfoFilter.IsChecked == true,
        ShowLogWarnings = WarningsFilter.IsChecked == true,
        ShowLogErrors = ErrorsFilter.IsChecked == true,
        ConfigurationName = _configurations[Math.Max(0, ConfigurationBox.SelectedIndex)],
        SettingsTab = SettingsView?.ActiveTab ?? "",
    };

    // Picking a configuration fills the fields it sets; its arguments are added at launch.
    private void OnConfigurationChanged(object sender, SelectionChangedEventArgs e)
    {
        ShowConfigurationTip();
        if (_showingSettings)
        {
            return;
        }

        var settings = ReadSettings();
        if (_paths.Profile.Configuration(settings.ConfigurationName) is { } configuration)
        {
            ShowSettings(configuration.ApplyTo(settings));
        }
    }

    private void ShowConfigurationTip()
    {
        var configuration = _paths.Profile.Configuration(_configurations[Math.Max(0, ConfigurationBox.SelectedIndex)]);
        ConfigurationBox.ToolTip = configuration is null
            ? "A configuration from launcher.json: fills the fields it sets and adds its arguments."
            : string.Join(Environment.NewLine, new[] { configuration.Description, "Arguments: " + string.Join(" ", configuration.Arguments) }.OfType<string>());
    }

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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AddLine($"Couldn't save settings: {e.Message}", LogKind.Warning);
        }
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (ReleaseBox is not null)
        {
            ReleaseBox.IsEnabled = RunMode.IsChecked == true;
        }

        // Loading the latest save decides the start itself.
        if (StartBox is not null)
        {
            StartBox.IsEnabled = LoadSaveMode.IsChecked != true;
        }
    }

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
        StartLog();
        if (EmbedBox.IsChecked == true)
        {
            // Tab can leave focus deliberately on the launcher; a new Play should give it to the game.
            _keepLauncherFocus = false;
            GameTab.IsChecked = true;
        }
        PlayAsync(started: started);
        return started.Task;
    }

    private void BuildOnly(object sender, RoutedEventArgs e) => StartBuild();

    // Build only: the steps Run would take, with a fresh log, and no game started after them. True when it built.
    private Task<bool> StartBuild()
    {
        if (_busy)
        {
            return Task.FromResult(false);
        }

        StartLog();
        return BuildOnlyAsync();
    }

    private void StartLog()
    {
        ClearLog(this, new RoutedEventArgs());
        _lockHintShown = false;
    }

    // Stops games left running from the game's bin folder, such as one an earlier launcher started.
    private async Task StopStraysAsync()
    {
        if (_background)
        {
            return;
        }

        string binFolder = Path.Combine(_paths.GameFolder, "bin");
        foreach (int id in await Task.Run(() => RunningProcess.KillStrays(_paths.Profile.ResolvedExeName + ".exe", binFolder)))
        {
            AddLine($"Stopped a game that was still running (process {id})", LogKind.Warning);
        }
    }

    private async Task<bool> BuildOnlyAsync()
    {
        var settings = ReadSettings();
        SaveSettings();
        // Hot reload builds nothing ahead of dotnet watch, so the build is Run's, in the configuration the mode uses.
        settings.Release = settings.Configuration == "Release";
        settings.Mode = LaunchMode.Run;
        _stopRequested = false;
        SetBusy(true, "Checking what changed");

        bool built = false;
        try
        {
            // The game holds its DLLs, so it's stopped as Play stops it.
            await StopGameAsync();
            await StopStraysAsync();

            built = await PrepareGameAsync(settings, _paths with { RestartSlot = false }, null, buildOnly: true) is not null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            AddLine($"Couldn't build: {exception.Message}", LogKind.Error);
        }
        finally
        {
            SetBusy(false, _stopRequested ? "Stopped" : built ? "Built" : "Build failed");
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

        AddLine(load ? "Restart requested by the game (resume)" : "Restart requested by the game (new world)", LogKind.Step);
        PlayAsync(game, load);
    }

    // started, when given, gets whether the game's window showed.
    private async void PlayAsync(RunningProcess? current = null, bool load = false, TaskCompletionSource<bool>? started = null)
    {
        if (_busy)
        {
            return;
        }

        var settings = ReadSettings();
        settings.LoadOverride = current is null ? null : load;
        SaveSettings();
        _stopRequested = false;
        var paths = _paths with { RestartSlot = current is not null && !_gameInRestartSlot };
        _restartingGame = current;
        SetBusy(true, "Checking what changed");

        bool replacing = false;
        try
        {
            if (current is null)
            {
                await StopGameAsync();
                await StopStraysAsync();
            }
            else
            {
                SetRestartStatus(current, "Checking what changed…");
            }

            var prepared = await PrepareGameAsync(settings, paths, current);
            if (prepared is not { } next || _stopRequested)
            {
                return;
            }

            if (current is not null)
            {
                if (load && !await SaveForRestartAsync(current))
                {
                    return;
                }
                if (_stopRequested)
                {
                    return;
                }

                SetRestartStatus(current, "Starting the new build…");
                StopButton.IsEnabled = false;
                await StopGameAsync();
            }

            _restartingGame = null;
            string? saveFolder = load ? current?.Command.Environment[_paths.Restart.SavesVariable] : null;
            await RunGameAsync(next.Plan.Game, settings.Watches, next.Seconds, next.Paths, settings.Configuration, saveFolder, started);
            replacing = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            AddLine($"Couldn't {(current is null ? "start" : "restart")} the game: {exception.Message}", LogKind.Error);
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
                SetBusy(false, _stopRequested ? "Stopped" : current is null ? "Start failed" : "Restart failed");
                if (!_stopRequested)
                {
                    ShowGameError();
                }
            }
            // Does nothing once the window has shown. Otherwise the game didn't start.
            started?.TrySetResult(false);
        }
    }

    private async Task<(LaunchPlan Plan, double Seconds, RepoPaths Paths)?> PrepareGameAsync(LaunchSettings settings, RepoPaths paths, RunningProcess? current,
        bool buildOnly = false)
    {
        string configuration = settings.Configuration;
        bool mayReuseCurrent = current is not null && !_gameWatches && !settings.Watches && !settings.ForceFullBuild;
        bool currentSlot = _gameInRestartSlot;
        var prepared = await Task.Run(async () =>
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
                    return (Plan: reuse, Paths: active);
                }
            }

            return (Plan: CreatePlan(paths, await sources), Paths: paths);

            LaunchPlan CreatePlan(RepoPaths slot, SourceState slotSources) => LaunchPlan.Create(settings, slot, new LaunchState(
                stamp,
                BuildStamp.Read(slot.BuildStampFile(configuration)),
                BuildStamp.Read(slot.RestoreStampFile),
                slot.MissingContent(configuration),
                slotSources), restarting: current is not null);
        });
        if (_stopRequested)
        {
            return null;
        }

        var plan = prepared.Plan;
        AddLine("");
        AddLine(plan.Summary, LogKind.Step);
        SetBusy(true, plan.Build.Count == 0 && !buildOnly ? "Starting" : "Building");

        var buildTime = Stopwatch.StartNew();
        void ShowStep(string label)
        {
            if (current is not null)
            {
                SetRestartStatus(current, $"{label}…");
            }
        }

        bool built = await RunStepsAsync(plan.Build, plan, ShowStep);
        if (!built && !_stopRequested && plan.Fallback.Count > 0)
        {
            AddLine("Fast build failed, trying a full build", LogKind.Warning);
            built = await RunStepsAsync(plan.Fallback, plan, ShowStep);
        }

        if (!built)
        {
            return null;
        }

        double buildSeconds = buildTime.Elapsed.TotalSeconds;
        if (plan.Build.Count > 0)
        {
            AddLine($"Built in {buildSeconds:0.0} s", LogKind.Success);
        }

        if (settings.ForceFullBuild)
        {
            ForceFullBox.IsChecked = false;
            SaveSettings();
        }

        return (plan, buildSeconds, prepared.Paths);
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
                AddLine("Restart canceled because the current game could not be saved", LogKind.Error);
            }
            return saved;
        }
        catch (TimeoutException)
        {
            AddLine("Timed out waiting for the current game to save", LogKind.Error);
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
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AddLine($"Couldn't report restart progress: {exception.Message}", LogKind.Warning);
            return false;
        }
    }

    private async Task RunGameAsync(Command command, bool watches, double buildSeconds, RepoPaths paths, string configuration, string? saveFolder,
        TaskCompletionSource<bool>? started = null)
    {
        // The game opens its window inside the Game tab's host, which must be on screen to have a handle to give.
        bool embedded = EmbedBox.IsChecked == true;
        if (embedded && GameHost.Container == IntPtr.Zero)
        {
            GameTab.IsChecked = true;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        }
        embedded &= GameHost.Container != IntPtr.Zero;
        if (embedded)
        {
            command = command with { Arguments = [.. command.Arguments, "--parent-window", GameHost.Container.ToString()] };
        }

        string statusFile = Path.Combine(_paths.GameFolder, "obj", $"restart-{Guid.NewGuid():N}.status");
        Directory.CreateDirectory(Path.GetDirectoryName(statusFile)!);
        command = command with
        {
            Environment = new Dictionary<string, string?>(command.Environment)
            {
                [_paths.Restart.StatusVariable] = statusFile,
                [_paths.Restart.SavesVariable] = saveFolder ?? paths.SaveFolder(configuration),
                [TaskbarGroup.Variable] = TaskbarGroup.Id(_paths.Profile),
            },
        };
        AddLine($"> {command}", LogKind.Step);
        int reportedError = 0;
        RunningProcess game;
        try
        {
            var clock = Stopwatch.StartNew();
            game = RunningProcess.Start(command, line =>
            {
                var kind = Enqueue(line, watches ? $"[{clock.Elapsed.TotalSeconds,5:0.0}s] " : "");
                // dotnet watch can stay alive after a build or its game has failed.
                if (!watches && kind == LogKind.Error)
                {
                    Volatile.Write(ref reportedError, 1);
                }
                if (watches && kind == LogKind.Error)
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        if (!_busy && !_stopRequested && Reports(_game, statusFile))
                        {
                            ShowGameError();
                        }
                    });
                }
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
            });
        }
        catch (Win32Exception exception)
        {
            AddLine($"Couldn't start {command.FileName}: {exception.Message}", LogKind.Error);
            SetBusy(false, "Start failed");
            ShowGameError();
            return;
        }

        _game = game;
        _gameWatches = watches;
        _gameWindowShown = false;
        _gameView.Start();
        _gameInRestartSlot = paths.RestartSlot;
        SetBusy(false, watches ? "Hot reload running. Stop ends dotnet watch and the game." : "Game running");

        // dotnet watch starts the game as its own child, so only a direct run can be timed to its window.
        double? windowSeconds = watches ? null
            : await game.WaitForWindowAsync(TimeSpan.FromSeconds(60), embedded ? () => GameHost.HasGame : null);
        if (windowSeconds is { } elapsed)
        {
            AddLine($"Window after {elapsed:0.0} s (build {buildSeconds:0.0} s, total {buildSeconds + elapsed:0.0} s)", LogKind.Success);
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
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        // A running game can return -1 on close. Before a window opens, or with a reported error, it still indicates failure.
        bool openedWindow = windowSeconds.HasValue || (_game == game && _gameWindowShown);
        bool closedNormally = !watches && code == -1 && openedWindow && Volatile.Read(ref reportedError) == 0;
        bool failed = code != 0 && !closedNormally;
        string exitMessage = $"{(watches ? "dotnet watch" : "Game")} exited with code {code}";
        AddLine(exitMessage, failed ? LogKind.Error : LogKind.Step);
        if (_game == game)
        {
            _game = null;
            SetBusy(_busy, _busy ? StatusText.Text : failed ? exitMessage : "Ready");
            if (!_busy && !_stopRequested && failed)
            {
                ShowGameError();
            }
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
            AddLine($"{step.Label}: {step}", LogKind.Step);
            RunningProcess running;
            try
            {
                // A quiet step still shows warnings, such as MSBuild retrying a copy onto a locked DLL.
                running = RunningProcess.Start(step, line =>
                {
                    if (!step.Quiet || LogLine.Classify(line) == LogKind.Warning)
                    {
                        Enqueue(line);
                    }
                });
            }
            catch (Win32Exception exception)
            {
                AddLine($"Couldn't start {step.FileName}: {exception.Message}", LogKind.Error);
                return false;
            }

            _step = running;
            var time = Stopwatch.StartNew();
            int code = await running.WaitAsync();
            _step = null;
            if (_stopRequested)
            {
                AddLine("Stopped", LogKind.Warning);
                return false;
            }

            AddLine($"  {time.Elapsed.TotalSeconds:0.0} s", LogKind.Step);

            if (code != 0)
            {
                AddLine($"{step.Label} failed with code {code}", step.Quiet ? LogKind.Warning : LogKind.Error);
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
        AddLine("");
        AddLine("Build exe", LogKind.Step);

        string status;
        try
        {
            status = await BuildExeAsync();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            AddLine($"Couldn't build the exe: {exception.Message}", LogKind.Error);
            status = "Build exe failed";
        }

        SetBusy(false, status);
    }

    // Publishes, smoke tests and zips. Returns the status to end on.
    private async Task<string> BuildExeAsync()
    {
        string commit = await Task.Run(() =>
        {
            string hash = BuildStamp.Git(_paths.Root, "rev-parse", "--short", "HEAD").Trim();
            bool dirty = BuildStamp.Git(_paths.Root, "status", "--porcelain").Trim().Length > 0;
            return (hash == "" ? "nogit" : hash) + (dirty ? "-dirty" : "");
        });
        var plan = PublishPlan.Create(_paths, DateTime.Now, commit);

        try
        {
            if (Directory.Exists(_paths.PublishFolder))
            {
                Directory.Delete(_paths.PublishFolder, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AddLine($"Couldn't clear {_paths.PublishFolder}. Is the published game running? {exception.Message}", LogKind.Error);
            return "Build exe failed";
        }

        var time = Stopwatch.StartNew();
        if (!await RunStepsAsync([plan.Publish], null))
        {
            return _stopRequested ? "Stopped" : "Build exe failed";
        }

        AddLine($"Published in {time.Elapsed.TotalSeconds:0.0} s", LogKind.Success);

        SetBusy(true, "Smoke test");
        if (!await SmokeTestAsync(plan.SmokeTest))
        {
            return _stopRequested ? "Stopped" : "Smoke test failed";
        }

        SetBusy(true, "Zipping");
        await Task.Run(() =>
        {
            File.Delete(plan.ZipPath);
            ZipFile.CreateFromDirectory(_paths.PublishFolder, plan.ZipPath, CompressionLevel.Optimal, includeBaseDirectory: true);
        });
        double megabytes = new FileInfo(plan.ZipPath).Length / (1024.0 * 1024.0);
        AddLine($"Built {plan.ZipPath} ({megabytes:0} MB) in {time.Elapsed.TotalSeconds:0.0} s", LogKind.Success);
        return "Exe built";
    }

    // One hidden frame from the published exe. It must exit 0 within two minutes.
    private async Task<bool> SmokeTestAsync(Command command)
    {
        AddLine($"{command.Label}: {command}", LogKind.Step);
        var running = RunningProcess.Start(command, line => Enqueue(line));
        _step = running;
        var wait = running.WaitAsync();
        bool finished = await Task.WhenAny(wait, Task.Delay(TimeSpan.FromMinutes(2))) == wait;
        _step = null;
        if (!finished)
        {
            running.Kill();
            AddLine("Smoke test took over two minutes", LogKind.Error);
            return false;
        }

        if (_stopRequested)
        {
            return false;
        }

        if (wait.Result != 0)
        {
            AddLine($"Smoke test failed with code {wait.Result}", LogKind.Error);
            return false;
        }

        AddLine("Smoke test passed", LogKind.Success);
        return true;
    }

    private void OnLauncherKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Tab || e.KeyboardDevice.Modifiers != ModifierKeys.None || OptionsTab.IsChecked == true)
        {
            return;
        }

        e.Handled = true;
        if (e.IsRepeat)
        {
            return;
        }

        bool showGame = PlayTab.IsChecked == true;
        var tab = showGame ? GameTab : PlayTab;
        // Keep the keyboard in the launcher so another Tab can switch back.
        _keepLauncherFocus = showGame;
        tab.IsChecked = true;
        tab.Focus();
    }

    // § toggles Play and Stop. Text boxes take typed characters first, so § still types in them.
    private void OnTextInput(object sender, TextCompositionEventArgs e)
    {
        if (e.Text == "§")
        {
            e.Handled = true;
            if (StopButton.IsEnabled)
                Stop(sender, e);
            else if (PlayButton.IsEnabled)
                Play(sender, e);
        }
    }

    private async void Stop(object sender, RoutedEventArgs e) => await StopAsync();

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
        _game = null;
        StopButton.IsEnabled = _busy;
        ShowGamePlaying();
        if (game is not null)
        {
            // The view clears at once; the kill can take a moment.
            GameHost.Visibility = Visibility.Hidden;
            RestoreLauncherFocus();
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
        bool loading = EmbedBox.IsChecked == true && (_busy || starting) && !GameHost.HasGame;
        if (loading && !_loadingTime.IsRunning)
        {
            _loadingTime.Restart();
            UpdateLoadingTime();
            _loadingTimer.Start();
        }
        else if (!loading && _loadingTime.IsRunning)
        {
            _loadingTimer.Stop();
            _loadingTime.Reset();
        }
        GameLoading.Visibility = Shown(loading);
    }

    private void UpdateLoadingTime() => GameLoadingTime.Text = $"{(int)_loadingTime.Elapsed.TotalSeconds} s";

    // The toolbar's play icon is lit while a game runs.
    private void ShowGamePlaying()
    {
        if (_game is not null)
        {
            GamePlayButton.Foreground = (Brush)FindResource("AccentBrush");
        }
        else
        {
            GamePlayButton.ClearValue(ForegroundProperty);
        }
    }

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;
        StatusText.Text = status;
        PlayButton.IsEnabled = !busy;
        BuildExeButton.IsEnabled = !busy;
        RunExeButton.IsEnabled = !busy;
        BuildButton.IsEnabled = !busy;
        StopButton.IsEnabled = busy || _game is not null;
        ShowGameSpinner();
        ShowGamePlaying();
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
        Progress.IsIndeterminate = busy;
    }

    private void ShowGameError()
    {
        if (GameTab.IsChecked != true)
        {
            return;
        }

        PlayTab.IsChecked = true;
        if (ErrorsFilter.IsChecked != true)
        {
            ErrorsFilter.IsChecked = true;
            OnLogFilterChanged(ErrorsFilter, new RoutedEventArgs());
        }
        Dispatcher.InvokeAsync(Log.ScrollToEnd, DispatcherPriority.Loaded);
    }

    private LogKind Enqueue(string text, string prefix = "")
    {
        var kind = LogLine.Classify(text);
        Write(new LogLine(prefix + text, kind));
        if (!_lockHintShown && LogLine.IsLockedFile(text))
        {
            _lockHintShown = true;
            AddLine(
                "A running Super.Cook.Tool may be holding DLLs in super\\tools\\Super.Cook.Tool\\bin. Close it and build again.",
                LogKind.Warning);
        }
        return kind;
    }

    private void AddLine(string text, LogKind kind = LogKind.Output) => Write(new LogLine(text, kind));

    // In background mode the log also goes to standard output, for the test driving the launcher.
    private void Write(LogLine line)
    {
        _pending.Enqueue(line);
        _remoteLog?.Invoke(line.Text);
        if (_background)
        {
            Console.Out.WriteLine(line.Text);
            Console.Out.Flush();
        }
    }

    private void FlushLog()
    {
        if (_pending.IsEmpty)
        {
            return;
        }

        bool atEnd = IsLogAtEnd();

        // One paragraph per line: WPF only re-lays-out the new blocks, whereas one huge
        // paragraph is re-measured in full on every change. Cap per tick to stay responsive.
        var blocks = Log.Document.Blocks;
        var batch = new List<Block>();
        for (int i = 0; i < MaxLinesPerFlush && _pending.TryDequeue(out var line); i++)
        {
            var text = line.Text.Length > MaxLineLength ? line.Text[..MaxLineLength] + "…" : line.Text;
            var run = new Run(text);
            if (BrushFor(line.Kind) is { } brush)
            {
                run.Foreground = brush;
            }

            if (line.Kind == LogKind.Step)
            {
                run.FontWeight = FontWeights.SemiBold;
            }

            var block = new Paragraph(run) { Margin = new Thickness(0) };
            _logHistory.Enqueue((line.Kind, block));
            CountLogLine(line.Kind, 1);
            if (IsLogKindVisible(line.Kind))
            {
                batch.Add(block);
            }
        }

        blocks.AddRange(batch);
        while (_logHistory.Count > MaxLogLines)
        {
            var (kind, block) = _logHistory.Dequeue();
            CountLogLine(kind, -1);
            if (IsLogKindVisible(kind))
            {
                blocks.Remove(block);
            }
        }

        ShowLogCounts();
        if (atEnd)
        {
            Log.ScrollToEnd();
        }
    }

    private void CountLogLine(LogKind kind, int change)
    {
        if (kind == LogKind.Warning)
        {
            _warningLines += change;
        }
        else if (kind == LogKind.Error)
        {
            _errorLines += change;
        }
    }

    // The number beside each filter's icon: the lines of its kind in the log, shown or not.
    private void ShowLogCounts()
    {
        InfoCount.Text = (_logHistory.Count - _warningLines - _errorLines).ToString();
        WarningsCount.Text = _warningLines.ToString();
        ErrorsCount.Text = _errorLines.ToString();
    }

    private bool IsLogAtEnd() => Log.VerticalOffset + Log.ViewportHeight >= Log.ExtentHeight - 4;

    private bool IsLogKindVisible(LogKind kind) => kind switch
    {
        LogKind.Warning => WarningsFilter.IsChecked == true,
        LogKind.Error => ErrorsFilter.IsChecked == true,
        _ => InfoFilter.IsChecked == true,
    };

    private void OnLogFilterChanged(object sender, RoutedEventArgs e)
    {
        bool atEnd = IsLogAtEnd();
        double offset = Log.VerticalOffset;
        var blocks = Log.Document.Blocks;
        blocks.Clear();
        blocks.AddRange(_logHistory.Where(entry => IsLogKindVisible(entry.Kind)).Select(entry => entry.Block));

        if (atEnd)
        {
            Log.ScrollToEnd();
        }
        else
        {
            Log.ScrollToVerticalOffset(offset);
        }
    }

    private Brush? BrushFor(LogKind kind) => kind switch
    {
        LogKind.Error => (Brush)FindResource("ErrorBrush"),
        LogKind.Warning => (Brush)FindResource("WarningBrush"),
        LogKind.Step => (Brush)FindResource("SecondaryTextBrush"),
        LogKind.Success => (Brush)FindResource("SuccessBrush"),
        _ => null,
    };

    private void ClearLog(object sender, RoutedEventArgs e)
    {
        _pending.Clear();
        _logHistory.Clear();
        _warningLines = 0;
        _errorLines = 0;
        ShowLogCounts();
        Log.Document.Blocks.Clear();
    }

    private void OpenLogs(object sender, RoutedEventArgs e) => OpenFolder(_paths.Logs);

    private void OpenDist(object sender, RoutedEventArgs e) => OpenFolder(_paths.Dist);

    // The published exe, started on its own: it outlives the launcher and its output isn't logged, as for a player.
    private void RunExe(object sender, RoutedEventArgs e)
    {
        string exe = _paths.PublishedExe;
        if (!File.Exists(exe))
        {
            AddLine($"There's no {exe} yet. Build exe makes it.", LogKind.Error);
            return;
        }

        AddLine($"Run exe: {exe}", LogKind.Step);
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

        // A plain game keeps running. dotnet watch has no window of its own, so it would be left with no way to stop it.
        if (_gameWatches)
        {
            _game?.Kill();
        }

        base.OnClosing(e);
    }

    // Moves the window when the title bar's empty part is dragged. Double click maximizes.
    private void DragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximize(sender, e);
            return;
        }

        if (WindowState == WindowState.Maximized)
        {
            RestoreUnderCursor(e);
        }

        DragMove();
    }

    // Restores a maximized window so it sits under the cursor, as the native title bar does.
    private void RestoreUnderCursor(MouseButtonEventArgs e)
    {
        var position = e.GetPosition(this);
        double ratio = position.X / ActualWidth;
        var screen = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice.Transform(PointToScreen(position))
            ?? PointToScreen(position);
        WindowState = WindowState.Normal;
        Left = screen.X - RestoreBounds.Width * ratio;
        Top = screen.Y - 16;
    }

    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void ToggleMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private void OnStateChanged(object? sender, EventArgs e)
    {
        // Segoe MDL2 Assets: E922 maximize, E923 restore. MaximizedBounds keeps a maximized window on the screen.
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Content = maximized ? "" : "";
        MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
    }
}
