using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Super.Launcher;

// The fields of a settings file as a form: a checkbox for a bool, a text box for a number or string (a dropdown when
// launcher.json lists its choices), a swatch for a colour, a row of swatches for an array of colours, a row of number
// boxes for a vector (two to four numbers), JSON text for any other array, and a header that
// opens and closes for an object, with a checkbox that turns every on/off field under it on or off. Values are read and
// written through get and set, so a page decides where they go. The editors are in SettingsForm.Editors.cs.
internal sealed partial class SettingsForm
{
    private const double LabelWidth = 280;
    private const double Indent = 16;

    private static readonly Geometry ChevronOpen = Geometry.Parse("M4 6L8 10L12 6");
    private static readonly Geometry ChevronClosed = Geometry.Parse("M6 4L10 8L6 12");

    private readonly SettingsProfile _profile;
    private readonly Func<string, JsonNode?> _get;
    private readonly Action<string, JsonNode?> _set;
    private readonly Func<string, bool> _ignored;
    private readonly Control _resources;
    private readonly List<FieldRow> _rows = [];
    private readonly List<GroupRow> _groups = [];
    private readonly ColorPicker _picker;
    private string _query = "";

    public SettingsForm(SettingsProfile profile, Func<string, JsonNode?> get, Action<string, JsonNode?> set, Func<string, bool> ignored,
        Control resources)
    {
        _profile = profile;
        _get = get;
        _set = set;
        _ignored = ignored;
        _resources = resources;
        _picker = new ColorPicker(resources);
    }

    public StackPanel Panel { get; } = new() { Margin = new Thickness(0, 4, 0, 16) };

    // Open groups by path, kept across rebuilds.
    public HashSet<string> Expanded { get; set; } = [];

    // What a field or group does, by path, shown over its path when the pointer rests on its name.
    public Func<string, string?> Tip { get; init; } = _ => null;

    // Called for each field row as it's made, to add to it (the overrides page adds a reset button).
    public Action<FieldRow>? RowAdded { get; set; }

    // Called for each group as it's made, before its fields.
    public Action<GroupRow>? GroupAdded { get; set; }

    public IReadOnlyList<FieldRow> Rows => _rows;

    public IReadOnlyList<GroupRow> Groups => _groups;

    public ColorPicker Picker => _picker;

    // Lays out the fields of shape: the file's own structure, so a value the file lacks gets no row.
    public void Build(JsonObject shape)
    {
        Panel.Children.Clear();
        _rows.Clear();
        _groups.Clear();

        // The picker's popup hangs from the form, so it's in the tree whichever swatch opens it.
        Panel.Children.Add(_picker.Popup);
        AddFields(Panel, shape, "", 0);
        Refresh();
        Filter(_query);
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
        _query = query.Trim().ToLowerInvariant();
        bool searching = _query != "";
        foreach (var row in _rows)
        {
            row.Visible = !searching || row.SearchText.Contains(_query);
            row.Element.IsVisible = row.Visible;
        }

        // Innermost groups first, so an outer group sees whether its inner ones still show.
        for (int i = _groups.Count - 1; i >= 0; i--)
        {
            var group = _groups[i];
            bool visible = !searching || group.Rows.Any(row => row.Visible);
            group.Element.IsVisible = visible;
            group.SetOpen(searching ? visible : Expanded.Contains(group.Path));
        }
    }

    private IBrush Brush(string key) => _resources.ThemeBrush(key);

    private void AddFields(Panel parent, JsonObject shape, string prefix, int depth)
    {
        foreach (var (key, value) in shape)
        {
            string path = SettingsPath.Join(prefix, key);
            if (_ignored(path) || _profile.IsHidden(path))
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
        var chevron = new global::Avalonia.Controls.Shapes.Path { Width = 16, Height = 16, Stroke = Brush("TextBrush"), StrokeThickness = 1.4, StrokeJoin = PenLineJoin.Round,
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
        header.Cursor = new Cursor(StandardCursorType.Hand);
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
        header.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left)
            {
                return;
            }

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
        };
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
        label.Foreground = Brush("SecondaryTextBrush");
        var trailing = TrailingPanel();
        var row = new FieldRow(path, grid, label, trailing, $"{label.Text} {path}".ToLowerInvariant());
        var editor = MakeEditor(row, shape);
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
            text.Inlines.Add(new Run(path) { Foreground = Brush("SecondaryTextBrush") });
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

    private bool IsOn(string path) => _get(path) is JsonValue value && value.TryGetValue(out bool on) && on;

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
            var on = group.Rows.Where(row => row.IsToggle).Select(row => IsOn(row.Path)).Distinct().ToList();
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

    // Typed text: invalid text marks the box and isn't written.
    private void Commit(FieldRow row, TextBox box, JsonNode? value, bool allowNull = false)
    {
        bool valid = value is not null || allowNull;
        Mark(box, valid);
        ToolTip.SetTip(box, valid ? null : "Not a valid value: it isn't saved.");
        if (valid)
        {
            Commit(row, value);
        }
    }

    // A valid box has its own border back, which the focus and hover styles colour; an invalid one is marked.
    private void Mark(TextBox box, bool valid)
    {
        if (valid)
        {
            box.ClearValue(TemplatedControl.BorderBrushProperty);
        }
        else
        {
            box.BorderBrush = Brush("ErrorBrush");
        }
    }
}
