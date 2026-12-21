using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace Super.Launcher;

// The list on the left: kinds, groups and recordings with their status, the search and the filters, and the details of
// what is picked.
internal sealed partial class RecordingsView
{
    private CancellationTokenSource _spinners = new();

    // The picked row takes the theme's accent (its hover shade when the tree isn't focused) with the usual text, not the
    // system's bright highlight, which hid the text.
    private void StyleTree()
    {
        _tree.Background = this.ThemeBrush("PanelBrush");
        _tree.Foreground = this.ThemeBrush("TextBrush");
        _tree.BorderThickness = new Thickness(0);
        var accent = this.ThemeBrush("AccentBrush");
        var hover = this.ThemeBrush("HoverBrush");
        var text = this.ThemeBrush("TextBrush");
        foreach (string key in new[] { "TreeViewItemBackgroundSelected", "TreeViewItemBackgroundSelectedPointerOver", "TreeViewItemBackgroundSelectedPressed" })
        {
            _tree.Resources[key] = accent;
        }

        foreach (string key in new[] { "TreeViewItemBackgroundPointerOver", "TreeViewItemBackgroundPressed" })
        {
            _tree.Resources[key] = hover;
        }

        foreach (string key in new[] { "TreeViewItemForeground", "TreeViewItemForegroundPointerOver", "TreeViewItemForegroundPressed", "TreeViewItemForegroundSelected", "TreeViewItemForegroundSelectedPointerOver", "TreeViewItemForegroundSelectedPressed" })
        {
            _tree.Resources[key] = text;
        }

        _tree.Styles.Add(new RecordingsStyles());
    }

    // WPF's rows step in 19 px a level, with the arrow 4 px in and the icon at 22. The template sets the indent through a
    // converter and the arrow's margin as local values, which a style can't beat, so they are set here, once the template
    // is there and whenever the level changes.
    private static void Tighten(TreeViewItem item)
    {
        Grid? header = null;
        Panel? arrow = null;
        void Apply()
        {
            if (header is not null)
            {
                header.Margin = new Thickness(item.Level * 19, 0, 0, 0);
            }

            if (arrow is not null)
            {
                // A row with no children has a narrower arrow box, which would put its icon 4 px off the rows beside it.
                arrow.Margin = new Thickness(4, 0, 6, 0);
                arrow.Width = 16;
            }
        }

        item.TemplateApplied += (_, e) =>
        {
            header = e.NameScope.Find<Grid>("PART_Header");
            arrow = e.NameScope.Find<Panel>("PART_ExpandCollapseChevronContainer");
            Apply();
        };
        item.PropertyChanged += (_, e) =>
        {
            if (e.Property == TreeViewItem.LevelProperty)
            {
                Apply();
            }
        };
    }

    // Shows these entries as the script's list would, for tests that don't run a script.
    internal void ShowEntries(IReadOnlyList<RecordingEntry> entries)
    {
        _entries = entries;
        BuildTree();
    }

    private bool Matches(RecordingEntry entry) => entry.Status switch
    {
        RecordingStatus.Passed => _showPassed.IsChecked == true,
        RecordingStatus.Failed => _showFailed.IsChecked == true,
        _ => _showNotRun.IsChecked == true,
    };

    // Builds the tree again from the entries, the filters and the search, keeping what was picked and what was folded.
    private void BuildTree()
    {
        string? keep = (_tree.SelectedItem as TreeViewItem)?.Tag is Node node ? node.Key : _current?.Id;
        // Clearing drops the selection for a moment, which must not unload the video: ShowDetails runs once, at the end.
        _building = true;
        _spinners.Cancel();
        _spinners = new CancellationTokenSource();
        // Clearing doesn't drop the selection here as it does in WPF, so it is dropped first.
        _tree.SelectedItem = null;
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
                    Tighten(row);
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
            _tree.SelectedItem = reselect;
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

    private TreeViewItem? FirstLeaf() => _tree.Items.Cast<TreeViewItem>().SelectMany(kind => kind.Items.Cast<TreeViewItem>()).SelectMany(group => group.Items.Cast<TreeViewItem>()).FirstOrDefault();

    private static bool Same(TreeViewItem item, string? key) => key is not null && item.Tag is Node node && node.Key == key;

    // A kind or group node, worst status first: a failed recording inside shows as failed.
    private TreeViewItem Branch(string name, string key, IEnumerable<RecordingEntry> entries)
    {
        var list = entries.ToList();
        var status = list.Any(entry => entry.Status == RecordingStatus.Failed) ? RecordingStatus.Failed
            : list.All(entry => entry.Status == RecordingStatus.Passed) ? RecordingStatus.Passed : RecordingStatus.NotRun;
        var item = new TreeViewItem { Header = Row(status, $"{name} ({list.Count})"), Tag = new Node(key, [.. list.Select(entry => entry.Id)], null, name), IsExpanded = _query.Length > 0 || !_collapsed.Contains(key) };
        Tighten(item);
        item.PropertyChanged += (_, e) =>
        {
            if (e.Property == TreeViewItem.IsExpandedProperty && !_building)
            {
                if (item.IsExpanded)
                {
                    _collapsed.Remove(key);
                }
                else
                {
                    _collapsed.Add(key);
                }
            }
        };
        return item;
    }

    // A status icon: a line icon in a box of one size, so every row's icon sits the same, whatever it shows.
    private Control Icon(string geometry, string brush, bool spin = false)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 24, Height = 24, StrokeThickness = 2.5, StrokeJoin = PenLineJoin.Round, StrokeLineCap = PenLineCap.Round,
            Stroke = this.ThemeBrush(brush), Data = this.ThemeGeometry(geometry),
        };
        if (spin)
        {
            // Around the ring's own center, (12, 12) of its 24 unit grid.
            var turn = new RotateTransform();
            path.RenderTransform = turn;
            path.RenderTransformOrigin = RelativePoint.Center;
            var animation = new Animation
            {
                Duration = TimeSpan.FromSeconds(1.2),
                IterationCount = IterationCount.Infinite,
                Children =
                {
                    new KeyFrame { Cue = new Cue(0), Setters = { new Setter(RotateTransform.AngleProperty, 0d) } },
                    new KeyFrame { Cue = new Cue(1), Setters = { new Setter(RotateTransform.AngleProperty, 360d) } },
                },
            };
            _ = animation.RunAsync(path, _spinners.Token).ContinueWith(_ => { }, TaskScheduler.Default);
        }

        return new Grid
        {
            Width = 20, Height = 16, VerticalAlignment = VerticalAlignment.Center,
            Children = { new Viewbox { Width = 12, Height = 12, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = path } },
        };
    }

    // A tree row: the status glyph and the text. A recording being made turns, one waiting for its turn shows dots.
    private Control Row(RecordingStatus status, string text, string? id = null, IReadOnlyList<int>? matched = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        Control glyph;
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
            var strong = this.ThemeBrush("TextBrush");
            var faded = this.ThemeBrush("SecondaryTextBrush");
            label.Inlines ??= new InlineCollection();
            for (int i = 0; i < text.Length; i++)
            {
                bool hit = matched.Contains(i);
                label.Inlines.Add(new Run(text[i].ToString()) { FontWeight = hit ? FontWeight.Bold : FontWeight.Normal, Foreground = hit ? strong : faded });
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

    // The bar under the toolbar runs while the list is read or a recording is made; the list says so while it is empty.
    private void UpdateBusy()
    {
        bool busy = _listing || _running is not null;
        _activityBox.IsVisible = busy;
        if (!busy)
        {
            _activity.Text = "";
        }

        bool empty = _tree.Items.Count == 0;
        _treeHint.IsVisible = empty;
        _treeHint.Text = _listing ? (_entries.Count == 0 ? "Reading the recordings...\nThe first read after a change builds the game." : "Reading the list...")
            : _entries.Count == 0 ? "No recordings found.\nRefresh builds the game and reads the list again."
            : _query.Length > 0 ? $"Nothing matches \"{_query}\"."
            : "Nothing matches the filters.";
    }

    private void ShowDetails()
    {
        var node = (_tree.SelectedItem as TreeViewItem)?.Tag as Node;
        _current = node?.Entry;
        bool idle = _running is null && !_starting;
        _recordSelected.IsEnabled = idle && SelectedIds().Count > 0;
        _recordAll.IsEnabled = idle;
        _cancel.IsEnabled = _running is not null;
        _problem.IsVisible = false;
        _open.IsVisible = false;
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
            _problem.IsVisible = true;
        }

        string? file = VideoFile(entry);
        _open.IsVisible = true;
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
        _hint.IsVisible = true;
    }

    // The row under the pointer, if any.
    private static TreeViewItem? ItemAt(object? source) =>
        source is Visual visual ? visual.FindAncestorOfType<TreeViewItem>(includeSelf: true) : null;

    // What a tree row stands for: the ids Record selected sends, and the entry for a leaf.
    private sealed record Node(string Key, IReadOnlyList<string> Ids, RecordingEntry? Entry, string Title);
}
