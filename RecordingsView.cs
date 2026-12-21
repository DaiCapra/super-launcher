using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Super.Launcher;

// The Recordings tab: the game's recordings by kind and group with each one's last result, and buttons to make them.
// Everything goes through the game's script (see RecordingsProfile): -List -Json for the list, ids to record.
// The parts are in RecordingsView.Tree.cs (list and details), .Script.cs (the script), .Video.cs (the player) and
// .Actions.cs (open, context menu).
internal sealed partial class RecordingsView : Border
{
    private readonly TreeView _tree = new();
    private readonly LogPanel _logPanel = new();
    private readonly TextBlock _title = new() { FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _meta = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _problem = new() { TextWrapping = TextWrapping.Wrap, Padding = new Thickness(10, 6), Background = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromArgb(190, 10, 10, 12)), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom, IsVisible = false };
    private readonly TextBlock _hint = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 440, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _treeHint = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    private readonly ProgressBar _bar = new() { IsIndeterminate = true, Width = 80, Height = 4, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _activity = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel _activityBox = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), IsVisible = false };
    private readonly RadioButton _videoTab = new() { Content = "Video", GroupName = "RecordingsPane", IsChecked = true, Height = 32 };
    private readonly RadioButton _logTab = new() { Content = "Log", GroupName = "RecordingsPane", Height = 32 };
    private readonly Grid _videoPage = new();
    private readonly TextBox _search = new() { Padding = new Thickness(6, 5, 31, 5), PlaceholderText = "Search recordings" };
    private readonly VideoPlayer _video = new() { Opacity = 0, IsHitTestVisible = false };
    private readonly Button _play = new() { IsEnabled = false, Tag = false, Focusable = false };
    private readonly Button _stop = new() { IsEnabled = false, Tag = false, Focusable = false };
    private readonly Button _sound = new() { Width = 36, Height = 28, Padding = new Thickness(0), IsEnabled = false, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Focusable = false };
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1, IsEnabled = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
    private readonly TextBlock _clock = new() { VerticalAlignment = VerticalAlignment.Center, Width = 92, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 0, 12, 0) };
    private readonly DispatcherTimer _clockTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly HashSet<string> _queued = [];
    private readonly HashSet<string> _recordingIds = [];
    private string? _loadedVideo;
    private DateTime _loadedStamp;
    private string? _failedVideo;
    private DateTime _failedStamp;
    private bool _listing;
    private bool _starting;
    private bool _seeking;
    private bool _building;
    private bool _resumeAfterSeek;
    private bool _writingSeek;
    private bool _playing;
    private string _query = "";
    private readonly TextBlock _summary = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    private readonly Button _open = new() { Content = "Open", Padding = new Thickness(12, 4) };
    private readonly Button _recordAll = new() { Content = "Record all" };
    private readonly Button _recordSelected = new() { Content = "Record selected" };
    private readonly Button _cancel = new() { Content = "Cancel", IsEnabled = false };
    private readonly Button _refresh = new() { Content = "Refresh" };
    private readonly Button _openFolder = new() { Content = "Open folder" };
    private readonly CheckBox _showPassed = new() { Content = "Passed", IsChecked = true };
    private readonly CheckBox _showFailed = new() { Content = "Failed", IsChecked = true };
    private readonly CheckBox _showNotRun = new() { Content = "Not run", IsChecked = true };
    private readonly HashSet<string> _collapsed = [];
    private readonly DispatcherTimer _reload = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private FileSystemWatcher? _watcher;
    private RepoPaths? _paths;
    private RecordingsProfile? _profile;
    private IReadOnlyList<RecordingEntry> _entries = [];
    private RecordingEntry? _current;
    private Process? _running;
    private int _listVersion;
    private bool _loaded;

    public RecordingsView()
    {
        Background = this.ThemeBrush("WindowBrush");
        BorderBrush = this.ThemeBrush("PanelBorderBrush");
        BorderThickness = new Thickness(0, 1, 0, 0);
        BuildLayout();
        _reload.Tick += (_, _) =>
        {
            _reload.Stop();
            Reload();
        };
        AddHandler(KeyDownEvent, (_, e) => OnPreviewKeyDown(e), RoutingStrategies.Tunnel);
    }

    // The tree, for tests and for the tab to focus.
    public TreeView Tree => _tree;

    // What the page says, for tests.
    internal string SummaryText => _summary.Text ?? "";

    internal string TitleText => _title.Text ?? "";

    internal string ActivityText => _activityBox.IsVisible ? _activity.Text ?? "" : "";

    internal VideoPlayer Player => _video;

    internal Slider SeekBar => _seek;

    internal string ClockText => _clock.Text ?? "";

    internal string MetaText => _meta.Text ?? "";

    internal string HintText => _hint.IsVisible ? _hint.Text ?? "" : "";

    internal string TreeHintText => _treeHint.IsVisible ? _treeHint.Text ?? "" : "";

    // Whether the script's list has been asked for.
    public bool ListRead => _loaded;

    public void Load(RepoPaths paths, RecordingsProfile profile)
    {
        _paths = paths;
        _profile = profile;
        _watcher?.Dispose();
        _watcher = null;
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

    // Stops a running script and lets go of the video on the way out.
    public void Close()
    {
        Cancel();
        _watcher?.Dispose();
        _watcher = null;
        _reload.Stop();
        _clockTimer.Stop();
        // The window is closing: wait a moment for the player to stop, so the file is free when the launcher exits.
        _video.UnloadAsync().Wait(TimeSpan.FromSeconds(2));
    }

    private void BuildLayout()
    {
        var toolbar = new DockPanel { Margin = new Thickness(8, 6) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var button in new[] { _recordAll, _recordSelected, _cancel, _refresh, _openFolder })
        {
            button.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(button);
        }

        ToolTip.SetTip(_recordAll, "Make every recording");
        ToolTip.SetTip(_recordSelected, "Make the picked recording, or every one under the picked kind or group");
        ToolTip.SetTip(_cancel, "Stop the script this page started, and everything it started");
        ToolTip.SetTip(_refresh, "Build the game and read the list again");
        ToolTip.SetTip(_openFolder, "Show the picked recordings' videos in the file manager, or the results folder");
        ToolTip.SetTip(_open, "Open the video with the program the system picks");

        var filters = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        foreach (var box in new[] { _showPassed, _showFailed, _showNotRun })
        {
            box.Margin = new Thickness(0, 0, 12, 0);
            box.VerticalAlignment = VerticalAlignment.Center;
            box.IsCheckedChanged += (_, _) => BuildTree();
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
        _tree.SelectionChanged += (_, _) =>
        {
            if (!_building)
            {
                ShowDetails();
            }
        };
        _tree.DoubleTapped += OnDoubleClick;
        _tree.AddHandler(PointerPressedEvent, OnRightClick, RoutingStrategies.Tunnel);
        _tree.AddHandler(ContextRequestedEvent, OnContextRequested, RoutingStrategies.Tunnel);
        _tree.ContextMenu = new ContextMenu();
        StyleTree();
        _meta.Foreground = this.ThemeBrush("SecondaryTextBrush");
        _problem.Foreground = this.ThemeBrush("ErrorBrush");
        _hint.Foreground = this.ThemeBrush("SecondaryTextBrush");
        _treeHint.Foreground = this.ThemeBrush("SecondaryTextBrush");
        _clock.Foreground = this.ThemeBrush("SecondaryTextBrush");
        _activity.Foreground = this.ThemeBrush("SecondaryTextBrush");

        // The video, black behind it so a short clip doesn't float on the panel; the hint covers it when there's none.
        var screen = new Grid();
        screen.Children.Add(_video);
        screen.Children.Add(_hint);
        screen.Children.Add(_problem);
        var stage = new Border { Background = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromRgb(10, 10, 12)), Child = screen };

        // The same Play and Stop switch as the title bar's: the filled side is where the video is.
        _play.Classes.Add("PlaySegment");
        _stop.Classes.Add("StopSegment");
        _play.Content = this.ThemeGeometry("PlayIcon");
        _stop.Content = this.ThemeGeometry("StopIcon");
        ToolTip.SetTip(_play, "Play the video (Space)");
        ToolTip.SetTip(_stop, "Stop and go back to the start");
        var segments = new StackPanel { Orientation = Orientation.Horizontal };
        segments.Children.Add(_play);
        segments.Children.Add(_stop);
        var switchBox = new Border
        {
            Padding = new Thickness(1), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1),
            Background = this.ThemeBrush("TrackBrush"), BorderBrush = this.ThemeBrush("FieldBorderBrush"), Child = segments,
        };
        _sound.Classes.Add("IconButton");
        ShowSound();
        _seek.Classes.Add("SeekSlider");
        ToolTip.SetTip(_seek, "Left and Right step 1 s, with Shift one frame");

        var transport = new DockPanel { Margin = new Thickness(8, 4) };
        DockPanel.SetDock(switchBox, Dock.Left);
        DockPanel.SetDock(_sound, Dock.Left);
        DockPanel.SetDock(_open, Dock.Right);
        DockPanel.SetDock(_clock, Dock.Right);
        foreach (Control element in new Control[] { switchBox, _sound, _open, _clock, _seek })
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
        _video.Opened += (_, _) => OnVideoOpened();
        _video.Ended += (_, _) =>
        {
            // The video loops.
            _video.Play();
            ShowPlaying(true, stopped: false);
        };
        _video.Failed += (_, reason) => OnVideoFailed(reason);
        HookSeek();
        _clockTimer.Tick += (_, _) => Tick();

        // The video and the log are two tabs of the right pane; what is busy (the list, a recording) shows beside them, so
        // it is seen on either.
        _videoTab.Classes.Add("TabButton");
        _logTab.Classes.Add("TabButton");
        _videoTab.IsCheckedChanged += (_, _) => ShowPane();
        _logTab.IsCheckedChanged += (_, _) => ShowPane();
        _activityBox.Children.Add(_bar);
        _activityBox.Children.Add(_activity);
        var tabs = new DockPanel { Margin = new Thickness(4, 0, 0, 0) };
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

        _videoPage.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        _videoPage.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        _videoPage.Children.Add(stage);
        Grid.SetRow(transport, 1);
        _videoPage.Children.Add(transport);

        var pane = new Grid();
        pane.Children.Add(_videoPage);
        pane.Children.Add(_logPanel);

        var right = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        right.Children.Add(tabStrip);
        Grid.SetRow(pane, 1);
        right.Children.Add(pane);
        ShowPane();

        // The list, with its search on top.
        var searchBox = BuildSearch();
        var list = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        list.Children.Add(searchBox);
        Grid.SetRow(_tree, 1);
        list.Children.Add(_tree);
        Grid.SetRow(_treeHint, 1);
        list.Children.Add(_treeHint);
        var splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
        var body = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(260, GridUnitType.Pixel) { MinWidth = 180 },
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star) { MinWidth = 320 },
            },
        };
        body.Children.Add(list);
        Grid.SetColumn(splitter, 1);
        body.Children.Add(splitter);
        Grid.SetColumn(right, 2);
        body.Children.Add(right);

        var layout = new DockPanel();
        layout.Children.Add(toolbar);
        layout.Children.Add(body);
        Child = layout;
        ShowDetails();
    }

    private Grid BuildSearch()
    {
        Avalonia.Automation.AutomationProperties.SetName(_search, "Search recordings");
        ToolTip.SetTip(_search, "Fuzzy search by id, group or kind. Ctrl+F; Esc clears; Enter picks the first match.");
        var clear = new Button
        {
            Content = "×", Width = 24, Height = 24, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 2, 0), IsVisible = false,
        };
        ToolTip.SetTip(clear, "Clear search");
        Avalonia.Automation.AutomationProperties.SetName(clear, "Clear search");
        clear.Click += (_, _) =>
        {
            _search.Focus();
            _search.Clear();
        };
        // The property, not TextChanged, which can come a moment after the text does.
        _search.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                _query = (_search.Text ?? "").Trim();
                clear.IsVisible = !string.IsNullOrEmpty(_search.Text);
                BuildTree();
            }
        };
        var grid = new Grid { Margin = new Thickness(6, 6, 6, 4) };
        grid.Children.Add(_search);
        grid.Children.Add(clear);
        return grid;
    }

    // Esc and Enter in the search box, Ctrl+F anywhere on the page, and the video keys.
    private void OnPreviewKeyDown(KeyEventArgs e)
    {
        var control = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (e.Key == Key.F && e.KeyModifiers == control)
        {
            _search.Focus();
            _search.SelectAll();
            e.Handled = true;
        }
        else if (_search.IsFocused && e.Key == Key.Escape)
        {
            _search.Clear();
            e.Handled = true;
        }
        else if (_search.IsFocused && e.Key is Key.Enter or Key.Down)
        {
            if (FirstLeaf() is { } first)
            {
                _tree.SelectedItem = first;
                first.BringIntoView();
                if (e.Key == Key.Down)
                {
                    first.Focus();
                }
            }

            e.Handled = true;
        }
        else if (VideoKey(e.Key, e.KeyModifiers))
        {
            e.Handled = true;
        }
    }

    // Space plays and pauses, Left and Right step through the video. Only while it shows and nothing else wants the key:
    // text boxes and buttons keep theirs, and the tree keeps its arrows on a kind or group, which has no video.
    private bool VideoKey(Key key, KeyModifiers modifiers)
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (!_seek.IsEnabled || !_videoPage.IsVisible || focused is TextBox)
        {
            return false;
        }

        if (key == Key.Space && modifiers == KeyModifiers.None && focused is not Button)
        {
            TogglePlay();
            return true;
        }

        if (key is not (Key.Left or Key.Right) || modifiers is not (KeyModifiers.None or KeyModifiers.Shift))
        {
            return false;
        }

        // The game records at 30 frames a second. A frame step pauses, or playback would run straight past it.
        bool frame = modifiers == KeyModifiers.Shift;
        if (frame)
        {
            _video.Pause();
        }

        if (frame || !_playing)
        {
            ShowPlaying(false, stopped: false);
        }

        double step = frame ? 1.0 / 30 : 1;
        _seek.Value += key == Key.Left ? -step : step;
        return true;
    }

    // The pane shows the video or the log, as the tabs say.
    private void ShowPane()
    {
        bool log = _logTab.IsChecked == true;
        _videoPage.IsVisible = !log;
        _logPanel.IsVisible = log;
        if (log)
        {
            _logPanel.ScrollToEnd();
        }
    }

    private void Append(string text, LogKind kind = LogKind.Output) => _logPanel.Log.Add(text, kind);
}
