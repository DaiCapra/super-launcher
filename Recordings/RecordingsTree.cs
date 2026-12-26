using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Super.Launcher;

// The recordings as a tree: kinds, groups and recordings with their status. It keeps what is picked and what is folded
// when it is built again.
internal sealed class RecordingsTree : TreeView
{
    private readonly HashSet<string> _collapsed = [];
    private CancellationTokenSource _spinners = new();
    private bool _building;

    public RecordingsTree()
    {
        ApplyTheme();
        SelectionChanged += (_, _) =>
        {
            if (!_building)
            {
                PickChanged?.Invoke();
            }
        };
        // A right click picks the row under it, so the menu is for that row.
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed && ItemAt(e.Source) is { } item)
            {
                SelectedItem = item;
                item.Focus();
            }
        }, RoutingStrategies.Tunnel);
    }

    // Another row was picked, or none. Not raised by Build.
    public event Action? PickChanged;

    // What is picked, or null.
    public Node? Picked => NodeOf(SelectedItem);

    public IReadOnlyList<string> PickedIds => Picked?.Ids ?? [];

    // The recordings' rows, from the top.
    public IEnumerable<TreeViewItem> Leaves => Groups.SelectMany(Rows);

    protected override Type StyleKeyOverride => typeof(TreeView);

    private IEnumerable<TreeViewItem> Kinds => Rows(this);

    private IEnumerable<TreeViewItem> Groups => Kinds.SelectMany(Rows);

    // The row under the pointer, if any.
    public static TreeViewItem? ItemAt(object? source) => (source as Visual)?.FindAncestorOfType<TreeViewItem>(includeSelf: true);

    // What a row of the tree stands for.
    public static Node? NodeOf(object? item) => (item as TreeViewItem)?.Tag as Node;

    // Shows the entries that match the query, the best match first in each group.
    public void Build(IEnumerable<RecordingEntry> entries, string query, Func<string, RecordingStage> stageOf)
    {
        string? keep = Picked?.Key;
        // Clearing drops the selection for a moment, which must not unload the video: the page looks once, at the end.
        _building = true;
        _spinners.Cancel();
        _spinners = new CancellationTokenSource();
        // Clearing doesn't drop the selection here as it does in WPF, so it is dropped first.
        SelectedItem = null;
        Items.Clear();
        var found = new List<(RecordingEntry Entry, RecordingMatch Match)>();
        foreach (var entry in entries)
        {
            if (RecordingMatch.Find(query, entry) is { } match)
            {
                found.Add((entry, match));
            }
        }

        foreach (var kind in found.GroupBy(row => row.Entry.Kind).OrderBy(kind => kind.Key, StringComparer.OrdinalIgnoreCase))
        {
            var kindItem = Branch(kind.Key == "" ? "(no kind)" : kind.Key, "kind:" + kind.Key, [.. kind.Select(row => row.Entry)], query);
            foreach (var group in kind.GroupBy(row => row.Entry.Group).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
            {
                var groupItem = Branch(group.Key == "" ? "(no group)" : group.Key, $"group:{kind.Key}/{group.Key}", [.. group.Select(row => row.Entry)], query);
                // Without a query every score is the same.
                foreach (var (entry, match) in group.OrderByDescending(row => row.Match.Score).ThenBy(row => row.Entry.Id, StringComparer.OrdinalIgnoreCase))
                {
                    groupItem.Items.Add(Item(
                        new RecordingRow(entry.Id, entry.Status, stageOf(entry.Id), match.Positions, _spinners.Token),
                        new Node("id:" + entry.Id, [entry.Id], entry, entry.Id)));
                }

                kindItem.Items.Add(groupItem);
            }

            Items.Add(kindItem);
        }

        if (keep is not null)
        {
            SelectedItem = Kinds.Concat(Groups).Concat(Leaves).FirstOrDefault(item => NodeOf(item)?.Key == keep);
        }

        _building = false;
    }

    // A kind or group node, worst status first: a failed recording inside shows as failed.
    private TreeViewItem Branch(string name, string key, IReadOnlyList<RecordingEntry> entries, string query)
    {
        var status = entries.Any(entry => entry.Status == RecordingStatus.Failed) ? RecordingStatus.Failed
            : entries.All(entry => entry.Status == RecordingStatus.Passed) ? RecordingStatus.Passed : RecordingStatus.NotRun;
        var item = Item(
            new RecordingRow($"{name} ({entries.Count})", status, RecordingStage.None, [], default),
            new Node(key, [.. entries.Select(entry => entry.Id)], null, name));
        item.IsExpanded = query.Length > 0 || !_collapsed.Contains(key);
        item.PropertyChanged += (_, e) =>
        {
            if (e.Property != TreeViewItem.IsExpandedProperty || _building)
            {
                return;
            }

            if (item.IsExpanded)
            {
                _collapsed.Remove(key);
            }
            else
            {
                _collapsed.Add(key);
            }
        };
        return item;
    }

    private static TreeViewItem Item(RecordingRow row, Node node)
    {
        var item = new TreeViewItem { Header = row, Tag = node };
        Tighten(item);
        return item;
    }

    private static IEnumerable<TreeViewItem> Rows(ItemsControl parent) => parent.Items.Cast<TreeViewItem>();

    // The picked row takes the theme's accent (its hover shade when the tree isn't focused) with the usual text, not the
    // system's bright highlight, which hid the text.
    private void ApplyTheme()
    {
        Background = this.ThemeBrush("PanelBrush");
        Foreground = this.ThemeBrush("TextBrush");
        BorderThickness = new Thickness(0);
        SetResources("AccentBrush", "TreeViewItemBackgroundSelected", "TreeViewItemBackgroundSelectedPointerOver", "TreeViewItemBackgroundSelectedPressed");
        SetResources("HoverBrush", "TreeViewItemBackgroundPointerOver", "TreeViewItemBackgroundPressed");
        SetResources("TextBrush", "TreeViewItemForeground", "TreeViewItemForegroundPointerOver", "TreeViewItemForegroundPressed",
            "TreeViewItemForegroundSelected", "TreeViewItemForegroundSelectedPointerOver", "TreeViewItemForegroundSelectedPressed");
        Styles.Add(new RecordingsStyles());
    }

    private void SetResources(string brush, params string[] keys)
    {
        foreach (string key in keys)
        {
            Resources[key] = this.ThemeBrush(brush);
        }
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

    // The ids Record selected sends, and the entry for a leaf.
    internal sealed record Node(string Key, IReadOnlyList<string> Ids, RecordingEntry? Entry, string Title);
}
