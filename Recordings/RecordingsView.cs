using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Super.Launcher;

// The Recordings tab: the game's recordings by kind and group with each one's last result, and buttons to make them.
// Everything goes through the game's script (see RecordingsProfile): -List -Json for the list, ids to record.
// This page brings the parts together: RecordingsTree (the list), VideoPane (the player) and RecordingsScript. Its own are
// in RecordingsView.Layout.cs, .Script.cs (listing and recording) and .Actions.cs (open, context menu).
internal sealed partial class RecordingsView : Border
{
    private readonly RecordingsTree _tree = new();
    private readonly VideoPane _video = new();
    private readonly LogPanel _logPanel = new();
    private readonly SearchBox _search = new("Search recordings") { Margin = new Thickness(6, 6, 6, 4) };
    private readonly TextBlock _title = new() { FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _meta = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _treeHint = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    private readonly TextBlock _activity = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel _activityBox = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), IsVisible = false };
    private readonly RadioButton _videoTab = new() { Content = "Video", GroupName = "RecordingsPane", IsChecked = true, Height = 32 };
    private readonly RadioButton _logTab = new() { Content = "Log", GroupName = "RecordingsPane", Height = 32 };
    private readonly TextBlock _summary = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    private readonly Button _recordAll = new() { Content = "Record all" };
    private readonly Button _recordSelected = new() { Content = "Record selected" };
    private readonly Button _cancel = new() { Content = "Cancel", IsEnabled = false };
    private readonly Button _refresh = new() { Content = "Refresh" };
    private readonly Button _openFolder = new() { Content = "Open folder" };
    private readonly CheckBox _showPassed = new() { Content = "Passed", IsChecked = true };
    private readonly CheckBox _showFailed = new() { Content = "Failed", IsChecked = true };
    private readonly CheckBox _showNotRun = new() { Content = "Not run", IsChecked = true };
    private SettledFileWatch? _watch;
    private RepoPaths? _paths;
    private RecordingsProfile? _profile;
    private RecordingsScript? _script;
    private IReadOnlyList<RecordingEntry> _entries = [];
    private bool _listing;
    private int _listVersion;

    public RecordingsView()
    {
        Background = this.ThemeBrush("WindowBrush");
        BorderBrush = this.ThemeBrush("PanelBorderBrush");
        BorderThickness = new Thickness(0, 1, 0, 0);
        BuildLayout();
        HookControls();
        ShowPane();
        ShowDetails();
    }

    // The tree, for tests and for the tab to focus.
    public TreeView Tree => _tree;

    // What the page says, for tests.
    internal string SummaryText => _summary.Text ?? "";

    internal string TitleText => _title.Text ?? "";

    internal string ActivityText => _activityBox.IsVisible ? _activity.Text ?? "" : "";

    internal VideoPlayer Player => _video.Player;

    internal Slider SeekBar => _video.SeekBar;

    internal string ClockText => _video.ClockText;

    internal string MetaText => _meta.Text ?? "";

    internal string HintText => _video.HintText;

    internal string TreeHintText => _treeHint.IsVisible ? _treeHint.Text ?? "" : "";

    // Whether the script's list has been asked for.
    public bool ListRead { get; private set; }

    private string Query => _search.Text.Trim();

    private bool IsRecording => _script is { IsRunning: true };

    private bool IsIdle => _script is null or { IsIdle: true };

    public void Load(RepoPaths paths, RecordingsProfile profile)
    {
        _paths = paths;
        _profile = profile;
        _script = new RecordingsScript(paths, profile);
        _script.Output += OnOutput;
        Watch(ResultsFile);
        ShowDetails();
    }

    // Called when the tab opens: reads the list the first time.
    public void Shown()
    {
        if (!ListRead)
        {
            ListRead = true;
            Reload();
        }
    }

    // Stops a running script and lets go of the video on the way out.
    public void Close()
    {
        Cancel();
        _watch?.Dispose();
        _watch = null;
        _video.Close();
    }

    // Shows these entries as the script's list would, for tests that don't run a script.
    internal void ShowEntries(IReadOnlyList<RecordingEntry> entries)
    {
        _entries = entries;
        BuildTree();
    }

    // Esc and Enter in the search box, Ctrl+F anywhere on the page, and the video keys.
    private void OnPreviewKeyDown(KeyEventArgs e)
    {
        var control = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        var search = _search.Box;
        if (e.Key == Key.F && e.KeyModifiers == control)
        {
            search.Focus();
            search.SelectAll();
            e.Handled = true;
        }
        else if (search.IsFocused && e.Key == Key.Escape)
        {
            search.Clear();
            e.Handled = true;
        }
        else if (search.IsFocused && e.Key is Key.Enter or Key.Down)
        {
            if (_tree.Leaves.FirstOrDefault() is { } first)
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
        else if (_video.HandleKey(e.Key, e.KeyModifiers))
        {
            e.Handled = true;
        }
    }

    // The pane shows the video or the log, as the tabs say.
    private void ShowPane()
    {
        bool log = _logTab.IsChecked == true;
        _video.IsVisible = !log;
        _logPanel.IsVisible = log;
        if (log)
        {
            _logPanel.ScrollToEnd();
        }
    }

    // Whether the status filters let the entry through.
    private bool PassesFilters(RecordingEntry entry) => entry.Status switch
    {
        RecordingStatus.Passed => _showPassed.IsChecked == true,
        RecordingStatus.Failed => _showFailed.IsChecked == true,
        _ => _showNotRun.IsChecked == true,
    };

    // Shows the entries again, with the filters, the search and how far a run is, and what follows from them.
    private void BuildTree()
    {
        _tree.Build(_entries.Where(PassesFilters), Query, StageOf);

        int passed = _entries.Count(entry => entry.Status == RecordingStatus.Passed);
        int failed = _entries.Count(entry => entry.Status == RecordingStatus.Failed);
        _summary.Text = Query.Length > 0
            ? $"{_tree.Leaves.Count()} of {_entries.Count} recordings match"
            : $"{_entries.Count} recordings, {passed} passed, {failed} failed, {_entries.Count - passed - failed} not run";

        UpdateBusy();
        ShowDetails();
    }

    // The bar beside the tabs runs while the list is read or a recording is made; the list says so while it is empty.
    private void UpdateBusy()
    {
        bool busy = _listing || IsRecording;
        _activityBox.IsVisible = busy;
        if (!busy)
        {
            _activity.Text = "";
        }

        _treeHint.IsVisible = _tree.Items.Count == 0;
        _treeHint.Text = (_listing, _entries.Count) switch
        {
            (true, 0) => "Reading the recordings...\nThe first read after a change builds the game.",
            (true, _) => "Reading the list...",
            (false, 0) => "No recordings found.\nRefresh builds the game and reads the list again.",
            _ => Query.Length > 0 ? $"Nothing matches \"{Query}\"." : "Nothing matches the filters.",
        };
    }

    // The buttons, the title and the pane for what is picked.
    private void ShowDetails()
    {
        var node = _tree.Picked;
        _recordSelected.IsEnabled = IsIdle && _tree.PickedIds.Count > 0;
        _recordAll.IsEnabled = IsIdle;
        _cancel.IsEnabled = IsRecording;
        _video.OpenButton.IsVisible = node?.Entry is not null;
        _video.ShowProblem(node?.Entry?.Message ?? "");
        if (node is null)
        {
            _title.Text = "Recordings";
            _meta.Text = "";
            _video.ShowHint(_entries.Count == 0 ? "Nothing to show yet." : "Pick a recording to play its video.\nRight-click one to record it again.");
        }
        else if (node.Entry is not { } entry)
        {
            _title.Text = node.Title;
            _meta.Text = $"{node.Ids.Count} recordings";
            _video.ShowHint("Record selected makes all of them.");
        }
        else
        {
            _title.Text = entry.Id;
            _meta.Text = Meta(entry);
            ShowVideo(entry);
        }
    }

    // The entry's video, or why there is none to show.
    private void ShowVideo(RecordingEntry entry)
    {
        string? file = VideoFile(entry);
        _video.OpenButton.IsEnabled = file is not null;
        var stage = StageOf(entry.Id);
        if (stage != RecordingStage.None)
        {
            // The script rewrites this video: let go of it, and say where it is in the queue.
            _video.ShowHint(stage == RecordingStage.Recording ? "Recording now...\n" + _activity.Text : "Waiting its turn to be recorded.");
        }
        else if (file is null)
        {
            _video.ShowHint(entry.Status == RecordingStatus.Failed ? "The last try failed and left no video." : "Not recorded yet.\nRight-click it, or press Record selected.");
        }
        else
        {
            _video.Show(file);
        }
    }

    private RecordingStage StageOf(string id) => _script?.StageOf(id) ?? RecordingStage.None;

    // The line beside the title: kind and group, status, length and when it was made.
    private static string Meta(RecordingEntry entry)
    {
        var meta = new List<string>
        {
            entry.Group == "" ? entry.Kind : $"{entry.Kind} / {entry.Group}",
            entry.Status switch { RecordingStatus.Passed => "Passed", RecordingStatus.Failed => "Failed", _ => "Not run" },
        };
        if (entry.Seconds is { } seconds)
        {
            meta.Add($"{seconds:0.#} s");
        }

        if (entry.Finished is { } finished)
        {
            meta.Add($"made {finished.ToLocalTime():yyyy-MM-dd HH:mm}");
        }

        return string.Join("   ·   ", meta);
    }

    private void Append(string text, LogKind kind = LogKind.Output) => _logPanel.Log.Add(text, kind);
}
