using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace Super.Launcher;

// The fields of a settings file as a form: a checkbox for a bool, a text box for a number or string (a dropdown when
// launcher.json lists its choices), a swatch for a colour, a row of swatches for an array of colours, a row of number
// boxes for a vector (two to four numbers), JSON text for any other array, and a header that
// opens and closes for an object, with a checkbox that turns every on/off field under it on or off. Values are read and
// written through get and set, so a page decides where they go. FieldEditors makes the editors.
internal sealed class SettingsForm
{
    private const double LabelWidth = 280;
    private const double Indent = 16;

    private static readonly Geometry ChevronOpen = Geometry.Parse("M4 6L8 10L12 6");
    private static readonly Geometry ChevronClosed = Geometry.Parse("M6 4L10 8L6 12");

    private readonly SettingsProfile _profile;
    private readonly Func<string, JsonNode?> _get;
    private readonly Action<string, JsonNode?> _set;
    private readonly Control _resources;
    private readonly List<FieldRow> _rows = [];
    private readonly List<GroupRow> _groups = [];
    private readonly FieldEditors _editors;

    public SettingsForm(SettingsProfile profile, Func<string, JsonNode?> get, Action<string, JsonNode?> set, Control resources)
    {
        _profile = profile;
        _get = get;
        _set = set;
        _resources = resources;
        _editors = new FieldEditors(profile, get, Commit, resources);
    }

    public StackPanel Panel { get; } = new() { Margin = new Thickness(0, 4, 0, 16) };

    // Open groups by path, kept across rebuilds.
    public HashSet<string> Expanded { get; set; } = [];

    // Paths that get no row, besides the profile's hidden ones.
    public Func<string, bool> Ignored { get; init; } = _ => false;

    // What a field or group does, by path, shown over its path when the pointer rests on its name.
    public Func<string, string?> Tip { get; init; } = _ => null;

    // Called for each field row as it's made, to add to it (the overrides page adds a reset button).
    public Action<FieldRow>? RowAdded { get; init; }

    // Called for each group as it's made, before its fields.
    public Action<GroupRow>? GroupAdded { get; init; }

    public IReadOnlyList<FieldRow> Rows => _rows;

    public IReadOnlyList<GroupRow> Groups => _groups;

    public ColorPicker Picker => _editors.Picker;

    // Lays out the fields of shape: the file's own structure, so a value the file lacks gets no row. Called once.
    public void Build(JsonObject shape, string query)
    {
        // The picker's popup hangs from the form, so it's in the tree whichever swatch opens it.
        Panel.Children.Add(Picker.Popup);
        AddFields(Panel, shape, "", 0);
        Refresh();
        Filter(query);
    }

    // Shows the current values, as after a reset.
    public void Refresh() => Refresh(_rows);

    public void Refresh(IEnumerable<FieldRow> rows)
    {
        foreach (var row in rows)
        {
            row.Refresh();
        }

        ShowToggles();
    }

    public void Filter(string query)
    {
        query = query.Trim().ToLowerInvariant();
        bool searching = query != "";
        foreach (var row in _rows)
        {
            row.Element.IsVisible = row.SearchText.Contains(query);
        }

        // A group's rows include its inner groups'.
        foreach (var group in _groups)
        {
            bool visible = !searching || group.Rows.Any(row => row.Element.IsVisible);
            group.Element.IsVisible = visible;
            group.SetOpen(searching ? visible : Expanded.Contains(group.Path));
        }
    }

    private void AddFields(Panel parent, JsonObject shape, string prefix, int depth)
    {
        foreach (var (key, value) in shape)
        {
            string path = SettingsPath.Join(prefix, key);
            if (Ignored(path) || _profile.IsHidden(path))
            {
                continue;
            }

            if (SettingsDocument.IsLeaf(value))
            {
                var row = MakeRow(path, value, depth);
                parent.Children.Add(row.Element);
                foreach (var group in _groups.Where(group => path.StartsWith(group.Path + ".", StringComparison.Ordinal)))
                {
                    group.Rows.Add(row);
                }
            }
            else
            {
                AddGroup(parent, (JsonObject)value!, path, depth);
            }
        }
    }

    private void AddGroup(Panel parent, JsonObject shape, string path, int depth)
    {
        var chevron = new Avalonia.Controls.Shapes.Path { Width = 16, Height = 16, Stroke = _resources.ThemeBrush("TextBrush"), StrokeThickness = 1.4, StrokeJoin = PenLineJoin.Round,
            StrokeLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center, Stretch = Stretch.None };
        var label = NameLabel(path);
        label.FontWeight = FontWeight.SemiBold;
        var title = new DockPanel { Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(chevron, Dock.Left);
        title.Children.Add(chevron);
        title.Children.Add(label);
        var toggle = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0), IsVisible = false };
        ToolTip.SetTip(toggle, "Turns every on/off field in this group on or off.");
        var trailing = TrailingPanel();

        // The fields' columns, so the checkbox stands over theirs.
        var header = Columns(depth);
        header.Background = Brushes.Transparent;
        header.Margin = new Thickness(0, 4, 0, 4);
        Grid.SetColumn(toggle, 1);
        header.Children.Add(title);
        header.Children.Add(toggle);
        header.Children.Add(trailing);
        var children = new StackPanel { Margin = new Thickness(Indent, 0, 0, 4) };
        var box = new StackPanel();
        box.Children.Add(header);
        box.Children.Add(children);
        parent.Children.Add(box);

        var group = new GroupRow(path, box, label, trailing, toggle, open =>
        {
            chevron.Data = open ? ChevronOpen : ChevronClosed;
            children.IsVisible = open;
        });
        _groups.Add(group);
        header.WhenClicked(() =>
        {
            bool open = !children.IsVisible;
            if (open)
            {
                Expanded.Add(path);
            }
            else
            {
                Expanded.Remove(path);
            }

            group.SetOpen(open);
        });
        group.SetOpen(false);
        toggle.Click += (_, _) => SetToggles(group, toggle.IsChecked == true);
        GroupAdded?.Invoke(group);
        AddFields(children, shape, path, depth + 1);
    }

    private FieldRow MakeRow(string path, JsonNode? shape, int depth)
    {
        var grid = Columns(depth);
        grid.Margin = new Thickness(0, 2, 0, 2);
        var label = NameLabel(path);
        label.Margin = new Thickness(0, 0, 10, 0);
        label.Foreground = _resources.ThemeBrush("SecondaryTextBrush");
        var trailing = TrailingPanel();
        var row = new FieldRow(path, grid, label, trailing, $"{label.Text} {path}".ToLowerInvariant());
        var editor = _editors.Make(row, shape);
        Grid.SetColumn(editor, 1);
        grid.Children.Add(label);
        grid.Children.Add(editor);
        grid.Children.Add(trailing);
        _rows.Add(row);
        RowAdded?.Invoke(row);
        return row;
    }

    // A field's or group's name. Its tooltip is what it does, when the tab says, over its path, and stays up while the
    // pointer rests there.
    private TextBlock NameLabel(string path)
    {
        var label = new TextBlock { Text = SettingsPath.Label(SettingsPath.Key(path)), VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis };
        if (Tip(path) is { } tip)
        {
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };
            text.Inlines!.Add(new Run(tip));
            text.Inlines.Add(new LineBreak());
            text.Inlines.Add(new Run(path) { Foreground = _resources.ThemeBrush("SecondaryTextBrush") });
            ToolTip.SetTip(label, text);
            ToolTip.SetShowDelay(label, 400);
        }
        else
        {
            ToolTip.SetTip(label, path);
        }

        return label;
    }

    private static Grid Columns(int depth)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(LabelWidth - depth * Indent, GridUnitType.Pixel));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        return grid;
    }

    private static StackPanel TrailingPanel()
    {
        var trailing = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(trailing, 2);
        return trailing;
    }

    private void SetToggles(GroupRow group, bool on)
    {
        var toggles = group.Rows.Where(row => row.IsToggle).ToList();
        foreach (var row in toggles)
        {
            _set(row.Path, JsonValue.Create(on));
        }

        Refresh(toggles);
    }

    // Each group's checkbox: on or off as its on/off fields are, a dash when they differ, and none without such fields.
    private void ShowToggles()
    {
        foreach (var group in _groups)
        {
            var on = group.Rows.Where(row => row.IsToggle).Select(row => _get(row.Path).IsTrue()).Distinct().ToList();
            group.Toggle.IsVisible = on.Count > 0;
            group.Toggle.IsChecked = on.Count == 1 ? on[0] : null;
        }
    }

    private void Commit(FieldRow row, JsonNode? value)
    {
        if (!row.Refreshing)
        {
            _set(row.Path, value);
            if (row.IsToggle)
            {
                ShowToggles();
            }
        }
    }
}
