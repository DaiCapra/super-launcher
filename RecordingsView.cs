using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Super.Launcher;

// The Recordings tab: the game's recordings by kind and group with each one's last result, and buttons to make them.
// Everything goes through the game's script (see RecordingsProfile): -List -Json for the list, ids to record.
internal sealed class RecordingsView : Border
{
    private readonly TreeView _tree = new();
    private readonly LogPanel _logPanel = new();
    private readonly TextBlock _title = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _meta = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _problem = new() { TextWrapping = TextWrapping.Wrap, Padding = new Thickness(10, 6, 10, 6), Background = new SolidColorBrush(Color.FromArgb(190, 10, 10, 12)), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed };
    private readonly TextBlock _hint = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 440, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _treeHint = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly ProgressBar _bar = new() { IsIndeterminate = true, Width = 80, Height = 4, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _activity = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel _activityBox = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Visibility = Visibility.Collapsed };
    private readonly RadioButton _videoTab = new() { Content = "Video", GroupName = "RecordingsPane", IsChecked = true, Height = 32 };
    private readonly RadioButton _logTab = new() { Content = "Log", GroupName = "RecordingsPane", Height = 32 };
    private readonly Grid _videoPage = new();
    private readonly TextBox _search = new() { Padding = new Thickness(6, 5, 31, 5), ToolTip = "Fuzzy search by id, group or kind. Ctrl+F; Esc clears; Enter picks the first match." };
    private readonly TextBlock _searchHint = new() { Text = "Search recordings", IsHitTestVisible = false, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly MediaElement _video = new() { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, Stretch = Stretch.Uniform, ScrubbingEnabled = true, IsMuted = true, Visibility = Visibility.Hidden };
    private readonly Button _play = new() { IsEnabled = false, ToolTip = "Play the video (Space)", Tag = false, Focusable = false };
    private readonly Button _stop = new() { IsEnabled = false, ToolTip = "Stop and go back to the start", Tag = false, Focusable = false };
    private readonly Button _sound = new() { Width = 36, Height = 28, Padding = new Thickness(0), IsEnabled = false, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Focusable = false };
    private readonly TextBlock _soundGlyph = new() { FontSize = 16, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1, IsEnabled = false, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0), ToolTip = "Left and Right step 1 s, with Shift one frame" };
    private readonly TextBlock _clock = new() { VerticalAlignment = VerticalAlignment.Center, Width = 92, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 0, 12, 0) };
    private readonly DispatcherTimer _clockTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly HashSet<string> _queued = [];
    private readonly HashSet<string> _recordingIds = [];
    private string? _loadedVideo;
    private DateTime _loadedStamp;
    private bool _listing;
    private bool _seeking;
    private bool _building;
    private bool _resumeAfterSeek;
    private bool _writingSeek;
    private double _soughtSeconds;
    private long _soughtAt;
    private bool _playing;
    private string _query = "";
    private readonly TextBlock _summary = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    private readonly Button _open = new() { Content = "Open", Padding = new Thickness(12, 4, 12, 4), ToolTip = "Open the video with the program Windows picks" };
    private readonly Button _recordAll = new() { Content = "Record all", ToolTip = "Make every recording" };
    private readonly Button _recordSelected = new() { Content = "Record selected", ToolTip = "Make the picked recording, or every one under the picked kind or group" };
    private readonly Button _cancel = new() { Content = "Cancel", IsEnabled = false, ToolTip = "Stop the script this page started, and everything it started" };
    private readonly Button _refresh = new() { Content = "Refresh", ToolTip = "Build the game and read the list again" };
    private readonly Button _openFolder = new() { Content = "Open folder", ToolTip = "Show the picked recordings' videos in Explorer, or the results folder" };
    private readonly CheckBox _showPassed = new() { Content = "Passed", IsChecked = true };
    private readonly CheckBox _showFailed = new() { Content = "Failed", IsChecked = true };
    private readonly CheckBox _showNotRun = new() { Content = "Not run", IsChecked = true };
    private readonly HashSet<string> _collapsed = [];
    private DispatcherTimer? _reload;
    private FileSystemWatcher? _watcher;
    private RepoPaths? _paths;
    private RecordingsProfile? _profile;
    private IReadOnlyList<RecordingEntry> _entries = [];
    private RecordingEntry? _current;
    private Process? _running;
    private int _listVersion;
    private bool _loaded;

    public void Load(RepoPaths paths, RecordingsProfile profile)
    {
        _paths = paths;
        _profile = profile;
        Background = this.ThemeBrush("WindowBrush");
        BorderBrush = this.ThemeBrush("PanelBorderBrush");
        BorderThickness = new Thickness(0, 1, 0, 0);

        var toolbar = new DockPanel { Margin = new Thickness(8, 6, 8, 6) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var button in new[] { _recordAll, _recordSelected, _cancel, _refresh, _openFolder })
        {
            button.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(button);
        }

        var filters = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        foreach (var box in new[] { _showPassed, _showFailed, _showNotRun })
        {
            box.Margin = new Thickness(0, 0, 12, 0);
            box.VerticalAlignment = VerticalAlignment.Center;
            box.Checked += (_, _) => BuildTree();
            box.Unchecked += (_, _) => BuildTree();
            filters.Children.Add(box);
        }

        _summary.Foreground = this.ThemeBrush("SecondaryTextBrush");
        buttons.Children.Add(filters);
        buttons.Children.Add(_summary);
        toolbar.Children.Add(buttons);
        DockPanel.SetDock(toolbar, Dock.Top);

        _recordAll.Click += (_, _) => Record([]);
        _recordSelected.Click += (_, _) => Record(SelectedIds());
        _cancel.Click += (_, _) => Cancel();
        _refresh.Click += (_, _) => Reload(build: true);
        _open.Click += (_, _) => OpenVideo();
        _openFolder.Click += (_, _) => OpenFolder();
        _tree.SelectedItemChanged += (_, _) =>
        {
            if (!_building)
            {
                ShowDetails();
            }
        };
        _tree.MouseDoubleClick += OnDoubleClick;
        _tree.PreviewMouseRightButtonDown += OnRightClick;
        _tree.ContextMenuOpening += OnContextMenuOpening;
        _tree.Background = this.ThemeBrush("PanelBrush");
        _tree.Foreground = this.ThemeBrush("TextBrush");
        _tree.BorderThickness = new Thickness(0);
        // The picked row takes the theme's accent (its hover shade when the tree isn't focused) with the usual text, not
        // Windows' bright highlight, which hid the text.
        _tree.Resources[SystemColors.HighlightBrushKey] = this.ThemeBrush("AccentBrush");
        _tree.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = this.ThemeBrush("HoverBrush");
        _tree.Resources[SystemColors.HighlightTextBrushKey] = this.ThemeBrush("TextBrush");
        _tree.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = this.ThemeBrush("TextBrush");
        _meta.Foreground = this.ThemeBrush("SecondaryTextBrush");
        _problem.Foreground = this.ThemeBrush("ErrorBrush");
        _hint.Foreground = this.ThemeBrush("SecondaryTextBrush");
        _treeHint.Foreground = this.ThemeBrush("SecondaryTextBrush");
        _clock.Foreground = this.ThemeBrush("SecondaryTextBrush");
        _bar.Foreground = this.ThemeBrush("AccentBrush");
        _activity.Foreground = this.ThemeBrush("SecondaryTextBrush");
        _searchHint.Foreground = this.ThemeBrush("DisabledTextBrush");

        // The video, black behind it so a short clip doesn't float on the panel; the hint covers it when there's none.
        var screen = new Grid();
        screen.Children.Add(_video);
        screen.Children.Add(_hint);
        screen.Children.Add(_problem);
        var stage = new Border { Background = new SolidColorBrush(Color.FromRgb(10, 10, 12)), Child = screen };

        // The same Play and Stop switch as the title bar's: the filled side is where the video is.
        _play.Style = (Style)FindResource("PlaySegment");
        _stop.Style = (Style)FindResource("StopSegment");
        _play.Content = FindResource("PlayIcon");
        _stop.Content = FindResource("StopIcon");
        var segments = new StackPanel { Orientation = Orientation.Horizontal };
        segments.Children.Add(_play);
        segments.Children.Add(_stop);
        var switchBox = new Border
        {
            Padding = new Thickness(1), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1),
            Background = this.ThemeBrush("TrackBrush"), BorderBrush = this.ThemeBrush("FieldBorderBrush"), Child = segments,
        };
        _soundGlyph.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = _sound });
        _sound.Content = _soundGlyph;
        ShowSound();
        _seek.Style = (Style)FindResource("SeekSlider");

        _open.Margin = new Thickness(0);
        var transport = new DockPanel { Margin = new Thickness(8, 4, 8, 4) };
        DockPanel.SetDock(switchBox, Dock.Left);
        DockPanel.SetDock(_sound, Dock.Left);
        DockPanel.SetDock(_open, Dock.Right);
        DockPanel.SetDock(_clock, Dock.Right);
        foreach (UIElement element in new UIElement[] { switchBox, _sound, _open, _clock, _seek })
        {
            transport.Children.Add(element);
        }

        _play.Click += (_, _) => TogglePlay();
        _stop.Click += (_, _) => StopPlayback();
        _sound.Click += (_, _) =>
        {
            _video.IsMuted = !_video.IsMuted;
            ShowSound();
        };
        _video.MediaOpened += (_, _) =>
        {
            // A shorter video clamps the slider's old value, which must not count as a seek.
            WriteSeek(() =>
            {
                _seek.Value = 0;
                _seek.Maximum = _video.NaturalDuration.HasTimeSpan ? Math.Max(0.1, _video.NaturalDuration.TimeSpan.TotalSeconds) : 1;
            });
            _video.Visibility = Visibility.Visible;
            _hint.Visibility = Visibility.Collapsed;
            _play.IsEnabled = _stop.IsEnabled = _sound.IsEnabled = _seek.IsEnabled = true;
        };
        _video.MediaEnded += (_, _) =>
        {
            _video.Position = TimeSpan.Zero;
            _video.Play();
        };
        _video.MediaFailed += (_, e) =>
        {
            StopVideo();
            _hint.Text = $"The video can't be played here: {e.ErrorException.Message}\nOpen plays it with the program Windows picks.";
            _hint.Visibility = Visibility.Visible;
        };
        HookSeek();
        _clockTimer.Tick += (_, _) => Tick();

        // The video and the log are two tabs of the right pane; what is busy (the list, a recording) shows beside them, so
        // it is seen on either.
        _videoTab.Style = this.ThemeStyle("TabButton");
        _logTab.Style = this.ThemeStyle("TabButton");
        _videoTab.Checked += (_, _) => ShowPane();
        _logTab.Checked += (_, _) => ShowPane();
        _activityBox.Children.Add(_bar);
        _activityBox.Children.Add(_activity);
        var tabs = new DockPanel { Margin = new Thickness(4, 0, 0, 0) };
        _activityBox.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(_activityBox, Dock.Right);
        tabs.Children.Add(_activityBox);
        var tabButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0) };
        tabButtons.Children.Add(_videoTab);
        tabButtons.Children.Add(_logTab);
        DockPanel.SetDock(tabButtons, Dock.Left);
        tabs.Children.Add(tabButtons);
        var what = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        what.Children.Add(_title);
        what.Children.Add(_meta);
        tabs.Children.Add(what);
        var tabStrip = new Border { Child = tabs, BorderBrush = BorderBrush, BorderThickness = new Thickness(0, 0, 0, 1) };

        _videoPage.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _videoPage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _videoPage.Children.Add(stage);
        Grid.SetRow(transport, 1);
        _videoPage.Children.Add(transport);

        var pane = new Grid();
        pane.Children.Add(_videoPage);
        pane.Children.Add(_logPanel);

        var right = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = new GridLength(1, GridUnitType.Star) } } };
        right.Children.Add(tabStrip);
        Grid.SetRow(pane, 1);
        right.Children.Add(pane);
        ShowPane();

        // The list, with its search on top.
        var searchBox = BuildSearch();
        var list = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = new GridLength(1, GridUnitType.Star) } } };
        list.Children.Add(searchBox);
        Grid.SetRow(_tree, 1);
        list.Children.Add(_tree);
        Grid.SetRow(_treeHint, 1);
        list.Children.Add(_treeHint);
        var splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
        var body = new Grid { ColumnDefinitions = { new() { Width = new GridLength(260), MinWidth = 180 }, new() { Width = GridLength.Auto }, new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 320 } } };
        body.Children.Add(list);
        Grid.SetColumn(splitter, 1);
        body.Children.Add(splitter);
        Grid.SetColumn(right, 2);
        body.Children.Add(right);

        var layout = new DockPanel();
        layout.Children.Add(toolbar);
        layout.Children.Add(body);
        Child = layout;
        PreviewKeyDown += OnPreviewKeyDown;

        _reload = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) =>
        {
            _reload!.Stop();
            Reload();
        }, Dispatcher);
        _reload.Stop();
        Watch(paths, profile);
        ShowDetails();
    }

    // Called when the tab opens: reads the list the first time.
    public void Shown()
    {
        if (!_loaded)
        {
            _loaded = true;
            Reload();
        }
    }

    // Stops a running script on the way out.
    public void Close() => Cancel();

    private string ScriptPath => Path.Combine(_paths!.Root, _profile!.Script);

    private ProcessStartInfo Start(IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = _paths!.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-File", ScriptPath }.Concat(arguments))
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    // Asks the script for the list, off the UI thread, and shows it when it comes. A newer ask wins. The script lists from
    // the game's last build; with build it builds first, which can take a minute.
    private async void Reload(bool build = false)
    {
        if (_paths is null)
        {
            return;
        }

        int version = ++_listVersion;
        _activity.Text = build ? "Building the game and reading the list..." : "Reading the list...";
        _listing = true;
        UpdateBusy();
        try
        {
            using var process = Process.Start(Start(build ? ["-List", "-Json", "-Build"] : ["-List", "-Json"]))
                ?? throw new InvalidOperationException("pwsh didn't start.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            string text = await output;
            string errors = await error;
            if (version != _listVersion)
            {
                return;
            }

            if (process.ExitCode != 0)
            {
                _summary.Text = "The list failed: see the log";
                Append($"The list failed (exit {process.ExitCode}): {errors.Trim()}", LogKind.Error);
                return;
            }

            _entries = RecordingEntry.ParseList(text);
            BuildTree();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or System.Text.Json.JsonException or IOException)
        {
            if (version == _listVersion)
            {
                _summary.Text = "The list couldn't be read: see the log";
                Append($"The list couldn't be read: {e.Message}", LogKind.Error);
            }
        }
        finally
        {
            if (version == _listVersion)
            {
                _listing = false;
                UpdateBusy();
            }
        }
    }

    // The bar under the toolbar runs while the list is read or a recording is made; the list says so while it is empty.
    private void UpdateBusy()
    {
        bool busy = _listing || _running is not null;
        _activityBox.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (!busy)
        {
            _activity.Text = "";
        }

        bool empty = _tree.Items.Count == 0;
        _treeHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        _treeHint.Text = _listing ? (_entries.Count == 0 ? "Reading the recordings...\nThe first read after a change builds the game." : "Reading the list...")
            : _entries.Count == 0 ? "No recordings found.\nRefresh builds the game and reads the list again."
            : _query.Length > 0 ? $"Nothing matches \"{_query}\"."
            : "Nothing matches the filters.";
    }

    private void Watch(RepoPaths paths, RecordingsProfile profile)
    {
        string file = Path.GetFullPath(Path.Combine(paths.Root, profile.Results));
        string folder = Path.GetDirectoryName(file)!;
        try
        {
            Directory.CreateDirectory(folder);
            _watcher = new FileSystemWatcher(folder, Path.GetFileName(file)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size, EnableRaisingEvents = true };
            FileSystemEventHandler changed = (_, _) => Dispatcher.BeginInvoke(() =>
            {
                _reload?.Stop();
                _reload?.Start();
            });
            _watcher.Changed += changed;
            _watcher.Created += changed;
            _watcher.Renamed += (_, _) => changed(this, null!);
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            Append($"Not watching {profile.Results}: {e.Message}", LogKind.Warning);
        }
    }

    private bool Matches(RecordingEntry entry) => entry.Status switch
    {
        RecordingStatus.Passed => _showPassed.IsChecked == true,
        RecordingStatus.Failed => _showFailed.IsChecked == true,
        _ => _showNotRun.IsChecked == true,
    };

    private void BuildTree()
    {
        string? keep = (_tree.SelectedItem as TreeViewItem)?.Tag is Node node ? node.Key : _current?.Id;
        // Clearing drops the selection for a moment, which must not unload the video: ShowDetails runs once, at the end.
        _building = true;
        _tree.Items.Clear();
        TreeViewItem? reselect = null;
        var found = new Dictionary<string, (int Score, IReadOnlyList<int> Positions)>();
        foreach (var entry in _entries.Where(Matches))
        {
            if (Score(entry) is { } match)
            {
                found[entry.Id] = match;
            }
        }

        foreach (var kind in _entries.Where(entry => found.ContainsKey(entry.Id)).GroupBy(entry => entry.Kind).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            var kindItem = Branch(kind.Key == "" ? "(no kind)" : kind.Key, "kind:" + kind.Key, kind);
            foreach (var group in kind.GroupBy(entry => entry.Group).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
            {
                var groupItem = Branch(group.Key == "" ? "(no group)" : group.Key, $"group:{kind.Key}/{group.Key}", group);
                foreach (var entry in _query.Length > 0 ? group.OrderByDescending(entry => found[entry.Id].Score).ThenBy(entry => entry.Id, StringComparer.OrdinalIgnoreCase)
                    : group.OrderBy(entry => entry.Id, StringComparer.OrdinalIgnoreCase))
                {
                    var row = new TreeViewItem { Header = Row(entry.Status, entry.Id, entry.Id, found[entry.Id].Positions), Tag = new Node("id:" + entry.Id, [entry.Id], entry, entry.Id) };
                    groupItem.Items.Add(row);
                    if (keep == "id:" + entry.Id || keep == entry.Id)
                    {
                        reselect = row;
                    }
                }

                kindItem.Items.Add(groupItem);
                reselect = Same(groupItem, keep) ? groupItem : reselect;
            }

            _tree.Items.Add(kindItem);
            reselect = Same(kindItem, keep) ? kindItem : reselect;
        }

        if (reselect is not null)
        {
            reselect.IsSelected = true;
        }

        _building = false;

        int passed = _entries.Count(entry => entry.Status == RecordingStatus.Passed);
        int failed = _entries.Count(entry => entry.Status == RecordingStatus.Failed);
        int shown = _tree.Items.Cast<TreeViewItem>().Sum(kind => kind.Items.Cast<TreeViewItem>().Sum(group => group.Items.Count));
        _summary.Text = _query.Length > 0
            ? $"{shown} of {_entries.Count} recordings match"
            : $"{_entries.Count} recordings, {passed} passed, {failed} failed, {_entries.Count - passed - failed} not run";

        UpdateBusy();
        ShowDetails();
    }

    // The entry's score for the query, or null when it doesn't match. Each word of the query has to match the id, the group
    // or the kind; the id counts most, and its matched characters are what the row highlights.
    private (int Score, IReadOnlyList<int> Positions)? Score(RecordingEntry entry)
    {
        var terms = _query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0)
        {
            return (0, []);
        }

        int total = 0;
        var positions = new SortedSet<int>();
        foreach (string term in terms)
        {
            var byId = FuzzyMatch.Find(term, entry.Id);
            var byGroup = FuzzyMatch.Find(term, entry.Group);
            var byKind = FuzzyMatch.Find(term, entry.Kind);
            int id = byId?.Score + 3 ?? int.MinValue;
            int other = Math.Max(byGroup?.Score ?? int.MinValue, byKind?.Score ?? int.MinValue);
            if (byId is null && byGroup is null && byKind is null)
            {
                return null;
            }

            total += Math.Max(id, other);
            if (byId is not null)
            {
                positions.UnionWith(byId.Positions);
            }
        }

        return (total, [.. positions]);
    }

    private Grid BuildSearch()
    {
        System.Windows.Automation.AutomationProperties.SetName(_search, "Search recordings");
        var clear = new Button
        {
            Content = "×", Width = 24, Height = 24, Padding = new Thickness(0), Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 2, 0), ToolTip = "Clear search", Visibility = Visibility.Collapsed,
        };
        System.Windows.Automation.AutomationProperties.SetName(clear, "Clear search");
        clear.Click += (_, _) =>
        {
            _search.Focus();
            _search.Clear();
        };
        _search.TextChanged += (_, _) =>
        {
            _query = _search.Text.Trim();
            clear.Visibility = _search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            _searchHint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            BuildTree();
        };
        return new Grid { Margin = new Thickness(6, 6, 6, 4), Children = { _search, _searchHint, clear } };
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.F && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            _search.Focus();
            _search.SelectAll();
            e.Handled = true;
        }
        else if (_search.IsKeyboardFocused && e.Key == System.Windows.Input.Key.Escape)
        {
            _search.Clear();
            e.Handled = true;
        }
        else if (_search.IsKeyboardFocused && e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Down)
        {
            if (FirstLeaf() is { } first)
            {
                first.IsSelected = true;
                first.BringIntoView();
                if (e.Key == System.Windows.Input.Key.Down)
                {
                    first.Focus();
                }
            }

            e.Handled = true;
        }
        else if (VideoKey(e.Key))
        {
            e.Handled = true;
        }
    }

    // Space plays and pauses, Left and Right step through the video. Only while it shows and nothing else wants the key:
    // text boxes and buttons keep theirs, and the tree keeps its arrows on a kind or group, which has no video.
    private bool VideoKey(System.Windows.Input.Key key)
    {
        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        var focused = System.Windows.Input.Keyboard.FocusedElement;
        if (!_seek.IsEnabled || !_videoPage.IsVisible || focused is TextBoxBase)
        {
            return false;
        }

        if (key == System.Windows.Input.Key.Space && modifiers == System.Windows.Input.ModifierKeys.None && focused is not ButtonBase)
        {
            TogglePlay();
            return true;
        }

        if (key is not (System.Windows.Input.Key.Left or System.Windows.Input.Key.Right)
            || modifiers is not (System.Windows.Input.ModifierKeys.None or System.Windows.Input.ModifierKeys.Shift))
        {
            return false;
        }

        // The game records at 30 frames a second. A frame step pauses, or playback would run straight past it.
        bool frame = modifiers == System.Windows.Input.ModifierKeys.Shift;
        if (frame)
        {
            _video.Pause();
        }

        if (frame || !_playing)
        {
            ShowPlaying(false, stopped: false);
        }

        double step = frame ? 1.0 / 30 : 1;
        _seek.Value += key == System.Windows.Input.Key.Left ? -step : step;
        return true;
    }

    private TreeViewItem? FirstLeaf() => _tree.Items.Cast<TreeViewItem>().SelectMany(kind => kind.Items.Cast<TreeViewItem>()).SelectMany(group => group.Items.Cast<TreeViewItem>()).FirstOrDefault();

    // The pane shows the video or the log, as the tabs say.
    private void ShowPane()
    {
        bool log = _logTab.IsChecked == true;
        _videoPage.Visibility = log ? Visibility.Collapsed : Visibility.Visible;
        _logPanel.Visibility = log ? Visibility.Visible : Visibility.Collapsed;
        if (log)
        {
            _logPanel.Box.ScrollToEnd();
        }
    }

    private static bool Same(TreeViewItem item, string? key) => key is not null && item.Tag is Node node && node.Key == key;

    // A kind or group node, worst status first: a failed recording inside shows as failed.
    private TreeViewItem Branch(string name, string key, IEnumerable<RecordingEntry> entries)
    {
        var list = entries.ToList();
        var status = list.Any(entry => entry.Status == RecordingStatus.Failed) ? RecordingStatus.Failed
            : list.All(entry => entry.Status == RecordingStatus.Passed) ? RecordingStatus.Passed : RecordingStatus.NotRun;
        var item = new TreeViewItem { Header = Row(status, $"{name} ({list.Count})"), Tag = new Node(key, [.. list.Select(entry => entry.Id)], null, name), IsExpanded = _query.Length > 0 || !_collapsed.Contains(key) };
        item.Expanded += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, item))
            {
                _collapsed.Remove(key);
            }
        };
        item.Collapsed += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, item))
            {
                _collapsed.Add(key);
            }
        };
        return item;
    }

    // A status icon: a line icon in a box of one size, so every row's icon sits the same, whatever it shows.
    private FrameworkElement Icon(string geometry, string brush, bool spin = false)
    {
        var path = new System.Windows.Shapes.Path
        {
            Width = 24, Height = 24, StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, Stroke = this.ThemeBrush(brush),
        };
        path.SetResourceReference(System.Windows.Shapes.Path.DataProperty, geometry);
        if (spin)
        {
            // Around the ring's own center, (12, 12) of its 24 unit grid.
            var turn = new RotateTransform(0, 12, 12);
            turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.2)) { RepeatBehavior = RepeatBehavior.Forever });
            path.RenderTransform = turn;
        }

        return new Grid
        {
            Width = 20, Height = 16, VerticalAlignment = VerticalAlignment.Center,
            Children = { new Viewbox { Width = 12, Height = 12, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = path } },
        };
    }

    // A tree row: the status glyph and the text. A recording being made turns, one waiting for its turn shows dots.
    private UIElement Row(RecordingStatus status, string text, string? id = null, IReadOnlyList<int>? matched = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        FrameworkElement glyph;
        if (id is not null && _running is not null && _recordingIds.Contains(id))
        {
            glyph = Icon("SpinnerIcon", "AccentBrush", spin: true);
        }
        else if (id is not null && _running is not null && _queued.Contains(id))
        {
            glyph = Icon("DotsIcon", "SecondaryTextBrush");
        }
        else
        {
            glyph = status switch
            {
                RecordingStatus.Passed => Icon("CheckIcon", "SuccessBrush"),
                RecordingStatus.Failed => Icon("CrossIcon", "ErrorBrush"),
                _ => Icon("CircleIcon", "DisabledTextBrush"),
            };
        }

        row.Children.Add(glyph);
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        if (matched is { Count: > 0 })
        {
            // What the search matched stands out; the rest of the id fades.
            for (int i = 0; i < text.Length; i++)
            {
                bool hit = matched.Contains(i);
                label.Inlines.Add(new System.Windows.Documents.Run(text[i].ToString()) { FontWeight = hit ? FontWeights.Bold : FontWeights.Normal, Foreground = this.ThemeBrush(hit ? "TextBrush" : "SecondaryTextBrush") });
            }
        }
        else
        {
            label.Text = text;
        }

        row.Children.Add(label);
        return row;
    }

    private IReadOnlyList<string> SelectedIds() => (_tree.SelectedItem as TreeViewItem)?.Tag is Node node ? node.Ids : [];

    private void ShowDetails()
    {
        var node = (_tree.SelectedItem as TreeViewItem)?.Tag as Node;
        _current = node?.Entry;
        _recordSelected.IsEnabled = _running is null && SelectedIds().Count > 0;
        _recordAll.IsEnabled = _running is null;
        _cancel.IsEnabled = _running is not null;
        _problem.Visibility = Visibility.Collapsed;
        _open.Visibility = Visibility.Collapsed;
        if (_current is not { } entry)
        {
            StopVideo();
            if (node is null)
            {
                _title.Text = "Recordings";
                _meta.Text = "";
                Hint(_entries.Count == 0 ? "Nothing to show yet." : "Pick a recording to play its video.\nRight-click one to record it again.");
            }
            else
            {
                _title.Text = node.Title;
                _meta.Text = $"{node.Ids.Count} recordings";
                Hint("Record selected makes all of them.");
            }

            return;
        }

        _title.Text = entry.Id;
        var meta = new List<string> { entry.Group == "" ? entry.Kind : $"{entry.Kind} / {entry.Group}" };
        meta.Add(entry.Status switch { RecordingStatus.Passed => "Passed", RecordingStatus.Failed => "Failed", _ => "Not run" });
        if (entry.Seconds is { } seconds)
        {
            meta.Add($"{seconds:0.#} s");
        }

        if (entry.Finished is { } finished)
        {
            meta.Add($"made {finished.ToLocalTime():yyyy-MM-dd HH:mm}");
        }

        _meta.Text = string.Join("   ·   ", meta);
        if (entry.Message != "")
        {
            _problem.Text = entry.Message;
            _problem.Visibility = Visibility.Visible;
        }

        string? file = VideoFile(entry);
        _open.Visibility = Visibility.Visible;
        _open.IsEnabled = file is not null;
        if (_running is not null && (_queued.Contains(entry.Id) || _recordingIds.Contains(entry.Id)))
        {
            // The script rewrites this video: let go of it, and say where it is in the queue.
            StopVideo();
            Hint(_recordingIds.Contains(entry.Id) ? "Recording now...\n" + _activity.Text : "Waiting its turn to be recorded.");
        }
        else if (file is null)
        {
            StopVideo();
            Hint(entry.Status == RecordingStatus.Failed ? "The last try failed and left no video." : "Not recorded yet.\nRight-click it, or press Record selected.");
        }
        else
        {
            ShowVideo(file);
        }
    }

    private void Hint(string text)
    {
        _hint.Text = text;
        _hint.Visibility = Visibility.Visible;
    }

    // Plays the video here, muted and looping. The same unchanged file is left playing.
    private void ShowVideo(string file)
    {
        var stamp = File.GetLastWriteTimeUtc(file);
        if (file == _loadedVideo && stamp == _loadedStamp)
        {
            return;
        }

        _loadedVideo = file;
        _loadedStamp = stamp;
        _hint.Visibility = Visibility.Collapsed;
        _video.Source = new Uri(file);
        _clockTimer.Start();
        PlayVideo();
    }

    // The play button plays, and while the video plays it is the pause button.
    private void TogglePlay()
    {
        if (_playing)
        {
            _video.Pause();
            ShowPlaying(false, stopped: false);
        }
        else
        {
            PlayVideo();
        }
    }

    private void PlayVideo()
    {
        _video.Play();
        ShowPlaying(true, stopped: false);
    }

    // Stops where a player would: paused on the first frame.
    private void StopPlayback()
    {
        _video.Pause();
        _video.Position = TimeSpan.Zero;
        ShowPlaying(false, stopped: true);
        Tick();
    }

    // The switch's filled side: Play (as Pause) while playing, Stop when stopped, neither when paused in the middle.
    private void ShowPlaying(bool playing, bool stopped)
    {
        _playing = playing;
        _play.Tag = playing;
        _stop.Tag = stopped;
        _play.Content = FindResource(playing ? "PauseIcon" : "PlayIcon");
        _play.ToolTip = playing ? "Pause the video (Space)" : "Play the video (Space)";
    }

    // The sound button, as the title bar's: the volume icon when it is on, the muted one in the accent. The video starts muted.
    private void ShowSound()
    {
        _soundGlyph.Text = (string)FindResource(_video.IsMuted ? "MuteIcon" : "VolumeIcon");
        if (_video.IsMuted)
        {
            _sound.Foreground = this.ThemeBrush("AccentBrush");
        }
        else
        {
            _sound.ClearValue(Control.ForegroundProperty);
        }

        _sound.ToolTip = _video.IsMuted ? "Unmute the video" : "Mute the video";
    }

    // Lets go of the file, which the recording script needs to overwrite.
    private void StopVideo()
    {
        _clockTimer.Stop();
        _video.Stop();
        _video.Source = null;
        _video.Visibility = Visibility.Hidden;
        _loadedVideo = null;
        _play.IsEnabled = _stop.IsEnabled = _sound.IsEnabled = _seek.IsEnabled = false;
        ShowPlaying(false, stopped: false);
        _seeking = false;
        WriteSeek(() => _seek.Value = 0);
        _clock.Text = "";
    }

    // The video follows the slider as it is clicked or dragged, holding still until the button is let go.
    private void HookSeek()
    {
        _seek.ValueChanged += (_, _) =>
        {
            if (!_writingSeek)
            {
                // A drag changes the value faster than the player can seek; the clock timer sends what is skipped here.
                if (!_seeking || Stopwatch.GetElapsedTime(_soughtAt).TotalMilliseconds >= 50)
                {
                    Seek();
                }

                ShowClock(TimeSpan.FromSeconds(_seek.Value));
            }
        };

        // A click on the track moves the slider there and is marked handled. Hand the press on to the thumb, so it can be
        // dragged on from there.
        _seek.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new System.Windows.Input.MouseButtonEventHandler((_, e) =>
        {
            if (e.Handled && _seek.Template.FindName("PART_Track", _seek) is Track { Thumb: { } thumb })
            {
                _seek.UpdateLayout();
                thumb.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(e.MouseDevice, e.Timestamp, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            }
        }), handledEventsToo: true);

        _seek.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) =>
        {
            _seeking = true;
            _resumeAfterSeek = _playing;
            _video.Pause();
            ShowPlaying(false, stopped: false);
        }));
        _seek.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
        {
            if (!_seeking)
            {
                return;
            }

            _seeking = false;
            if (_soughtSeconds != _seek.Value)
            {
                Seek();
            }

            if (_resumeAfterSeek)
            {
                PlayVideo();
            }
        }));
    }

    private void Seek()
    {
        _soughtSeconds = _seek.Value;
        _soughtAt = Stopwatch.GetTimestamp();
        _video.Position = TimeSpan.FromSeconds(_soughtSeconds);
    }

    // Moves the slider without seeking.
    private void WriteSeek(Action write)
    {
        _writingSeek = true;
        write();
        _writingSeek = false;
    }

    private void Tick()
    {
        if (!_video.NaturalDuration.HasTimeSpan)
        {
            return;
        }

        if (_seeking)
        {
            if (_soughtSeconds != _seek.Value && Stopwatch.GetElapsedTime(_soughtAt).TotalMilliseconds >= 50)
            {
                Seek();
            }

            return;
        }

        var position = _video.Position;
        WriteSeek(() => _seek.Value = Math.Min(_seek.Maximum, position.TotalSeconds));
        ShowClock(position);
    }

    private void ShowClock(TimeSpan position)
    {
        if (_video.NaturalDuration.HasTimeSpan)
        {
            _clock.Text = $"{Clock(position)} / {Clock(_video.NaturalDuration.TimeSpan)}";
        }
    }

    private static string Clock(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";

    private string? VideoFile(RecordingEntry entry)
    {
        if (entry.Path is not { Length: > 0 } path || _paths is null)
        {
            return null;
        }

        string full = Path.GetFullPath(Path.Combine(_paths.Root, path));
        return File.Exists(full) ? full : null;
    }

    // The picked recording's video, selected in Explorer; for a kind or group, the first of theirs that exists; with
    // none, the folder the results are written to.
    private void OpenFolder()
    {
        if (_paths is null || _profile is null)
        {
            return;
        }

        var picked = (_tree.SelectedItem as TreeViewItem)?.Tag is Node node ? node.Ids : [];
        string? video = _entries.Where(entry => picked.Contains(entry.Id)).Select(VideoFile).FirstOrDefault(file => file is not null);
        var info = video is not null
            ? new ProcessStartInfo("explorer.exe") { ArgumentList = { $"/select,{video}" } }
            : new ProcessStartInfo(ResultsFolder()) { UseShellExecute = true };
        try
        {
            Process.Start(info);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Append($"The folder didn't open: {e.Message}", LogKind.Warning);
        }
    }

    // The first source file whose text holds the id as a string literal, and the line it is on.
    private (string File, int Line)? FindCode(string id)
    {
        string literal = $"\"{id}\"";
        foreach (string folder in _profile!.Sources)
        {
            string root = Path.GetFullPath(Path.Combine(_paths!.Root, folder));
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).OrderBy(file => file, StringComparer.Ordinal))
            {
                try
                {
                    int line = 0;
                    foreach (string text in File.ReadLines(file))
                    {
                        line++;
                        if (text.Contains(literal, StringComparison.Ordinal))
                        {
                            return (file, line);
                        }
                    }
                }
                catch (IOException)
                {
                    // Skip a file that can't be read.
                }
            }
        }

        return null;
    }

    private void OpenCode(RecordingEntry entry)
    {
        if (FindCode(entry.Id) is not { } found)
        {
            return;
        }

        try
        {
            var info = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true };
            foreach (string argument in new[] { "/c", _profile!.Editor, "-g", $"{found.File}:{found.Line}" })
            {
                info.ArgumentList.Add(argument);
            }

            Process.Start(info);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Append($"{_profile!.Editor} didn't start: {e.Message}", LogKind.Warning);
        }
    }

    private string ResultsFolder()
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(Path.Combine(_paths!.Root, _profile!.Results)))!;
        Directory.CreateDirectory(folder);
        return folder;
    }

    private void OpenVideo()
    {
        if (_current is { } entry && VideoFile(entry) is { } file)
        {
            try
            {
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Append($"{file} didn't open: {e.Message}", LogKind.Warning);
            }
        }
    }

    // The row under the pointer, if any.
    private static TreeViewItem? ItemAt(object? source)
    {
        for (var element = source as DependencyObject; element is not null; element = ParentOf(element))
        {
            if (element is TreeViewItem item)
            {
                return item;
            }
        }

        return null;
    }

    // A double click on a recording plays its video. On a kind or group it only opens or closes the branch.
    private void OnDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ItemAt(e.OriginalSource) is { Tag: Node { Entry: { } } })
        {
            e.Handled = true;
            PlayPicked();
        }
    }

    // Plays the picked recording's video from where it is, or from the start if it had ended up elsewhere.
    private void PlayPicked()
    {
        if (_current is not { } entry || VideoFile(entry) is not { } file)
        {
            return;
        }

        if (file == _loadedVideo)
        {
            PlayVideo();
        }
        else
        {
            ShowVideo(file);
        }
    }

    // A right click picks the row under it, then the menu is built for what is picked.
    private void OnRightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ItemAt(e.OriginalSource) is { } item)
        {
            item.IsSelected = true;
            item.Focus();
        }
    }

    private void OnContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if ((_tree.SelectedItem as TreeViewItem)?.Tag is not Node node || ItemAt(e.OriginalSource) is null)
        {
            e.Handled = true;
            return;
        }

        var menu = new ContextMenu();
        MenuItem Add(string header, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
            return item;
        }

        bool idle = _running is null;
        if (node.Entry is { } entry)
        {
            bool hasVideo = VideoFile(entry) is not null;
            Add("Play", PlayPicked, hasVideo);
            Add("Record", () => Record([entry.Id]), idle);
            menu.Items.Add(new Separator());
            Add("Open with Windows", OpenVideo, hasVideo);
            Add("Show in Explorer", OpenFolder);
            if (_profile!.Sources.Length > 0)
            {
                Add("Open code", () => OpenCode(entry), FindCode(entry.Id) is not null);
            }
        }
        else
        {
            Add($"Record {node.Ids.Count} recordings", () => Record(node.Ids), idle && node.Ids.Count > 0);
            menu.Items.Add(new Separator());
            Add("Show in Explorer", OpenFolder);
        }

        _tree.ContextMenu = menu;
    }

    // A text run under the pointer isn't in the visual tree; its logical parent is.
    private static DependencyObject? ParentOf(DependencyObject element) =>
        element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

    private async void Record(IReadOnlyList<string> ids)
    {
        if (_running is not null || _paths is null)
        {
            return;
        }

        // What this run will make: the script rewrites those videos, so the player must not hold them.
        _queued.Clear();
        foreach (var id in ids.Count == 0 ? _entries.Select(entry => entry.Id) : ids.AsEnumerable())
        {
            _queued.Add(id);
        }

        _recordingIds.Clear();
        StopVideo();
        Process process;
        try
        {
            process = Process.Start(Start(ids)) ?? throw new InvalidOperationException("pwsh didn't start.");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _queued.Clear();
            Append($"Recording didn't start: {e.Message}", LogKind.Error);
            ShowDetails();
            return;
        }

        _running = process;
        _logPanel.Log.Restart();
        Append($"> {Path.GetFileName(ScriptPath)} {(ids.Count == 0 ? "(all)" : string.Join(' ', ids))}", LogKind.Step);
        _activity.Text = "Starting...";
        UpdateBusy();
        BuildTree();
        process.OutputDataReceived += (_, e) => Line(e.Data, status: true);
        process.ErrorDataReceived += (_, e) => Line(e.Data, status: true);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        ShowDetails();
        try
        {
            await process.WaitForExitAsync();
            Append(process.ExitCode == 0 ? "Done." : $"Finished with exit code {process.ExitCode}.", process.ExitCode == 0 ? LogKind.Success : LogKind.Error);
        }
        finally
        {
            _running = null;
            _queued.Clear();
            _recordingIds.Clear();
            process.Dispose();
            UpdateBusy();
            BuildTree();
            Reload();
        }
    }

    private void Cancel()
    {
        if (_running is { } process)
        {
            try
            {
                process.Kill(entireProcessTree: true);
                Append("Cancelled.", LogKind.Warning);
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // It had already ended.
            }
        }
    }

    // A line of the script's output, into the log. With status, it also shows beside the buttons, so a run says what it's
    // doing (building, which recording) without the log in view.
    private void Line(string? text, bool status = false)
    {
        if (text is null)
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            _logPanel.Log.AddOutput(text);
            if (status && _running is not null && text.Trim() is { Length: > 0 } shown)
            {
                _activity.Text = shown;
                Progress(shown);
            }
        });
    }

    // The script prints "Recording 2/5: id (...)" as it starts one and "id: passed, ..." or "id: failed ..." as it ends:
    // the tree shows which is turning and which still wait.
    private void Progress(string line)
    {
        var started = System.Text.RegularExpressions.Regex.Match(line, @"^Recording \d+/\d+: (\S+)");
        var ended = System.Text.RegularExpressions.Regex.Match(line, @"^(\S+): (passed|failed)\b");
        if (started.Success)
        {
            _recordingIds.Add(started.Groups[1].Value);
        }
        else if (ended.Success && _queued.Remove(ended.Groups[1].Value))
        {
            _recordingIds.Remove(ended.Groups[1].Value);
        }
        else
        {
            return;
        }

        BuildTree();
    }

    private void Append(string text, LogKind kind = LogKind.Output) => _logPanel.Log.Add(text, kind);

    // What a tree row stands for: the ids Record selected sends, and the entry for a leaf.
    private sealed record Node(string Key, IReadOnlyList<string> Ids, RecordingEntry? Entry, string Title);
}
