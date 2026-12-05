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
    private readonly string _settingsPath;
    private readonly ConcurrentQueue<LogLine> _pending = new();
    private readonly Queue<(LogKind Kind, Paragraph Block)> _logHistory = new();
    private readonly DispatcherTimer _flush;

    private RunningProcess? _step;
    private RunningProcess? _game;
    private bool _gameWatches;
    private bool _gameInRestartSlot;
    private RunningProcess? _restartingGame;
    private TaskCompletionSource<bool>? _restartSave;
    private bool _busy;
    private bool _stopRequested;
    private bool _lockHintShown;

    public MainWindow(RepoPaths paths)
    {
        _paths = paths;
        _settingsPath = paths.SettingsFile;
        InitializeComponent();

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
        ShowSettings(LaunchSettings.Load(_settingsPath));
        ExclusionFolderList.ItemsSource = DefenderExclusions.Folders(paths);

        // Output arrives on pool threads; it's added to the list in batches so a chatty build doesn't flood the UI.
        _flush = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => FlushLog(), Dispatcher);
        _flush.Start();

        AddLine($"{paths.Profile.Name}: {paths.Root}", LogKind.Step);
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        // Checked fires while InitializeComponent is still building the window, before the views exist.
        if (PlayView is null || OptionsView is null)
        {
            return;
        }

        bool options = OptionsTab.IsChecked == true;
        PlayView.Visibility = options ? Visibility.Collapsed : Visibility.Visible;
        OptionsView.Visibility = options ? Visibility.Visible : Visibility.Collapsed;
    }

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
        ReleaseBox.IsChecked = settings.Release;
        ForceFullBox.IsChecked = settings.ForceFullBuild;
        TieredJitBox.IsChecked = settings.TieredJit;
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
        Release = ReleaseBox.IsChecked == true,
        ForceFullBuild = ForceFullBox.IsChecked == true,
        TieredJit = TieredJitBox.IsChecked == true,
        Seed = SeedBox.Text,
        Graphics = _graphicsProfiles[Math.Max(0, GraphicsBox.SelectedIndex)],
        DebugChannels = DebugBox.Text,
        ExtraArgs = ExtraArgsBox.Text,
        ShowLogInfo = InfoFilter.IsChecked == true,
        ShowLogWarnings = WarningsFilter.IsChecked == true,
        ShowLogErrors = ErrorsFilter.IsChecked == true,
        ConfigurationName = _configurations[Math.Max(0, ConfigurationBox.SelectedIndex)],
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
        try
        {
            ReadSettings().Save(_settingsPath);
        }
        catch (IOException e)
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
    }

    // Each press of Play starts a fresh log. Restarts the game asks for keep it.
    private void Play(object sender, RoutedEventArgs e)
    {
        if (!_busy)
        {
            ClearLog(sender, e);
            _lockHintShown = false;
            PlayAsync();
        }
    }

    private void OnRestartRequested(string statusFile, bool load)
    {
        if (_game is not { } game || game.Command.Environment[_paths.Restart.StatusVariable] != statusFile)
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

    private async void PlayAsync(RunningProcess? current = null, bool load = false)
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
                string binFolder = Path.Combine(paths.GameFolder, "bin");
                foreach (int id in await Task.Run(() => RunningProcess.KillStrays(_paths.Profile.ResolvedExeName + ".exe", binFolder)))
                {
                    AddLine($"Stopped a game that was still running (process {id})", LogKind.Warning);
                }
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
            await RunGameAsync(next.Plan.Game, settings.Watches, next.Seconds, next.Paths, settings.Configuration, saveFolder);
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
            }
        }
    }

    private async Task<(LaunchPlan Plan, double Seconds, RepoPaths Paths)?> PrepareGameAsync(LaunchSettings settings, RepoPaths paths, RunningProcess? current)
    {
        string configuration = settings.Configuration;
        bool mayReuseCurrent = current is not null && !_gameWatches && !settings.Watches && !settings.ForceFullBuild;
        bool currentSlot = _gameInRestartSlot;
        var prepared = await Task.Run(() =>
        {
            string stamp = BuildStamp.Compute(paths);
            if (mayReuseCurrent)
            {
                var active = paths with { RestartSlot = currentSlot };
                var reuse = CreatePlan(active);
                if (reuse.Build.Count == 0)
                {
                    return (Plan: reuse, Paths: active);
                }
            }

            return (Plan: CreatePlan(paths), Paths: paths);

            LaunchPlan CreatePlan(RepoPaths slot) => LaunchPlan.Create(settings, slot, new LaunchState(
                stamp,
                BuildStamp.Read(slot.BuildStampFile(configuration)),
                BuildStamp.Read(slot.RestoreStampFile),
                slot.MissingContent(configuration),
                LaunchPlan.Sources(slot, configuration)), restarting: current is not null);
        });
        if (_stopRequested)
        {
            return null;
        }

        var plan = prepared.Plan;
        AddLine("");
        AddLine(plan.Summary, LogKind.Step);
        SetBusy(true, plan.Build.Count == 0 ? "Starting" : "Building");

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

    private async Task RunGameAsync(Command command, bool watches, double buildSeconds, RepoPaths paths, string configuration, string? saveFolder)
    {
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
        RunningProcess game;
        try
        {
            var clock = Stopwatch.StartNew();
            game = RunningProcess.Start(command, line =>
            {
                Enqueue(line, watches ? $"[{clock.Elapsed.TotalSeconds,5:0.0}s] " : "");
                if (_paths.Restart.Parse(line) is { } load)
                {
                    Dispatcher.InvokeAsync(() => OnRestartRequested(statusFile, load));
                }
                if (_paths.Restart.ParseSaveResult(line) is { } saved)
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        if (_restartingGame?.Command.Environment[_paths.Restart.StatusVariable] == statusFile)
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
            SetBusy(false, "Failed");
            return;
        }

        _game = game;
        _gameWatches = watches;
        _gameInRestartSlot = paths.RestartSlot;
        SetBusy(false, watches ? "Hot reload running. Stop ends dotnet watch and the game." : "Game running");

        // dotnet watch starts the game as its own child, so only a direct run can be timed to its window.
        if (!watches && await game.WaitForWindowAsync(TimeSpan.FromSeconds(60)) is { } windowSeconds)
        {
            AddLine($"Window after {windowSeconds:0.0} s (build {buildSeconds:0.0} s, total {buildSeconds + windowSeconds:0.0} s)", LogKind.Success);
        }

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
        AddLine($"{(watches ? "dotnet watch" : "Game")} exited with code {code}", code == 0 ? LogKind.Step : LogKind.Error);
        if (_game == game)
        {
            _game = null;
            SetBusy(_busy, _busy ? StatusText.Text : "Ready");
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
            SetBusy(false, "Build exe failed");
            return;
        }

        var time = Stopwatch.StartNew();
        if (!await RunStepsAsync([plan.Publish], null))
        {
            SetBusy(false, _stopRequested ? "Stopped" : "Build exe failed");
            return;
        }

        AddLine($"Published in {time.Elapsed.TotalSeconds:0.0} s", LogKind.Success);

        SetBusy(true, "Smoke test");
        if (!await SmokeTestAsync(plan.SmokeTest))
        {
            SetBusy(false, _stopRequested ? "Stopped" : "Smoke test failed");
            return;
        }

        SetBusy(true, "Zipping");
        await Task.Run(() =>
        {
            File.Delete(plan.ZipPath);
            ZipFile.CreateFromDirectory(_paths.PublishFolder, plan.ZipPath, CompressionLevel.Optimal, includeBaseDirectory: true);
        });
        double megabytes = new FileInfo(plan.ZipPath).Length / (1024.0 * 1024.0);
        AddLine($"Built {plan.ZipPath} ({megabytes:0} MB) in {time.Elapsed.TotalSeconds:0.0} s", LogKind.Success);
        SetBusy(false, "Exe built");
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

    // § plays, like the Play button. Text boxes take typed characters first, so § still types in them.
    private void OnTextInput(object sender, TextCompositionEventArgs e)
    {
        if (e.Text == "§")
        {
            e.Handled = true;
            Play(sender, e);
        }
    }

    private async void Stop(object sender, RoutedEventArgs e)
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
        if (game is not null)
        {
            await Task.Run(game.Kill);
        }
    }

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;
        StatusText.Text = status;
        PlayButton.IsEnabled = !busy;
        BuildExeButton.IsEnabled = !busy;
        StopButton.IsEnabled = busy || _game is not null;
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
        Progress.IsIndeterminate = busy;
    }

    private void Enqueue(string text, string prefix = "")
    {
        _pending.Enqueue(new LogLine(prefix + text, LogLine.Classify(text)));
        if (!_lockHintShown && LogLine.IsLockedFile(text))
        {
            _lockHintShown = true;
            _pending.Enqueue(new LogLine(
                "A running Super.Cook.Tool may be holding DLLs in super\\tools\\Super.Cook.Tool\\bin. Close it and build again.",
                LogKind.Warning));
        }
    }

    private void AddLine(string text, LogKind kind = LogKind.Output) => _pending.Enqueue(new LogLine(text, kind));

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
            if (IsLogKindVisible(line.Kind))
            {
                batch.Add(block);
            }
        }

        blocks.AddRange(batch);
        while (_logHistory.Count > MaxLogLines)
        {
            var (kind, block) = _logHistory.Dequeue();
            if (IsLogKindVisible(kind))
            {
                blocks.Remove(block);
            }
        }

        if (atEnd)
        {
            Log.ScrollToEnd();
        }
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
        Log.Document.Blocks.Clear();
    }

    private void OpenLogs(object sender, RoutedEventArgs e) => OpenFolder(_paths.Logs);

    private void OpenDist(object sender, RoutedEventArgs e) => OpenFolder(_paths.Dist);

    private static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        SaveSettings();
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
        // Segoe MDL2 Assets: E922 maximize, E923 restore. A maximized borderless window hangs over the screen edge.
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Content = maximized ? "" : "";
        MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
        BorderThickness = maximized ? new Thickness(7) : new Thickness(0);
    }
}
