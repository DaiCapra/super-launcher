using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Super.Launcher;

// The fields of a settings file as a form: a checkbox for a bool, a text box for a number or string (a dropdown when
// launcher.json lists its choices), a swatch and four boxes for a colour, a row of swatches for an array of colours,
// JSON text for any other array, and a header that
// opens and closes for an object, with a checkbox that turns every on/off field under it on or off. Values are read and
// written through get and set, so a page decides where they go.
internal sealed class SettingsForm
{
    private const double LabelWidth = 280;
    private const double Indent = 16;
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly SettingsProfile _profile;
    private readonly Func<string, JsonNode?> _get;
    private readonly Action<string, JsonNode?> _set;
    private readonly Func<string, bool> _ignored;
    private readonly FrameworkElement _resources;
    private readonly List<FieldRow> _rows = [];
    private readonly List<GroupRow> _groups = [];
    private readonly ColorPicker _picker;
    private string _query = "";

    public SettingsForm(SettingsProfile profile, Func<string, JsonNode?> get, Action<string, JsonNode?> set, Func<string, bool> ignored,
        FrameworkElement resources)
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

    // Called for each field row as it's made, to add to it (the overrides page adds a reset button).
    public Action<FieldRow>? RowAdded { get; set; }

    // Called for each group as it's made, before its fields.
    public Action<GroupRow>? GroupAdded { get; set; }

    public IReadOnlyList<FieldRow> Rows => _rows;

    public IReadOnlyList<GroupRow> Groups => _groups;

    // Lays out the fields of shape: the file's own structure, so a value the file lacks gets no row.
    public void Build(JsonObject shape)
    {
        Panel.Children.Clear();
        _rows.Clear();
        _groups.Clear();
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
            row.Element.Visibility = row.Visible ? Visibility.Visible : Visibility.Collapsed;
        }

        // Innermost groups first, so an outer group sees whether its inner ones still show.
        for (int i = _groups.Count - 1; i >= 0; i--)
        {
            var group = _groups[i];
            bool visible = !searching || group.Rows.Any(row => row.Visible);
            group.Element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            group.SetOpen(searching ? visible : Expanded.Contains(group.Path));
        }
    }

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
        var chevron = new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10, Width = 16, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = SettingsPath.Label(SettingsPath.Key(path)), FontWeight = FontWeights.SemiBold, ToolTip = path,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var title = new DockPanel { Margin = new Thickness(0, 0, 10, 0) };
        title.Children.Add(chevron);
        title.Children.Add(label);
        var toggle = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0), Visibility = Visibility.Collapsed,
            ToolTip = "Turns every on/off field in this group on or off." };
        var trailing = TrailingPanel();

        // The fields' columns, so the checkbox stands over theirs.
        var header = Columns(depth);
        header.Background = Brushes.Transparent;
        header.Cursor = Cursors.Hand;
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
            chevron.Text = open ? "" : "";
            children.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        });
        _groups.Add(group);
        header.MouseLeftButtonUp += (_, _) =>
        {
            bool open = children.Visibility != Visibility.Visible;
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

    private static Grid Columns(int depth)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth - depth * Indent) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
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
            group.Toggle.Visibility = on.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            group.Toggle.IsChecked = on.Count == 1 ? on[0] : null;
        }
    }

    private FieldRow MakeRow(string path, JsonNode? shape, int depth)
    {
        var grid = Columns(depth);
        grid.Margin = new Thickness(0, 2, 0, 2);
        var label = new TextBlock
        {
            Text = SettingsPath.Label(SettingsPath.Key(path)),
            ToolTip = path,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 10, 0),
            Foreground = (Brush)_resources.FindResource("SecondaryTextBrush"),
        };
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

    private FrameworkElement MakeEditor(FieldRow row, JsonNode? shape)
    {
        string path = row.Path;
        if (SettingsDocument.IsColor(shape))
        {
            return ColorEditor(row);
        }

        if (SettingsDocument.IsPalette(shape))
        {
            return PaletteEditor(row);
        }

        switch (shape?.GetValueKind())
        {
            case JsonValueKind.True or JsonValueKind.False:
            {
                var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
                box.Checked += (_, _) => Commit(row, JsonValue.Create(true));
                box.Unchecked += (_, _) => Commit(row, JsonValue.Create(false));
                row.IsToggle = true;
                row.Refresh = () => Quietly(row, () => box.IsChecked = IsOn(path));
                return box;
            }
            case JsonValueKind.Number:
            {
                var box = new TextBox { Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
                box.TextChanged += (_, _) => Commit(row, box, SettingsDocument.Number(box.Text, _get(path)));
                row.Refresh = () => Quietly(row, () => box.Text = _get(path)?.ToJsonString() ?? "");
                return box;
            }
            case JsonValueKind.String when _profile.ChoicesFor(path) is { } choices:
            {
                var box = new ComboBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
                box.SelectionChanged += (_, _) =>
                {
                    if (box.SelectedItem is string choice)
                    {
                        Commit(row, JsonValue.Create(choice));
                    }
                };
                row.Refresh = () => Quietly(row, () =>
                {
                    string current = _get(path) is JsonValue value && value.TryGetValue(out string? text) ? text : "";
                    box.ItemsSource = choices.Contains(current) ? choices : [current, .. choices];
                    box.SelectedItem = current;
                });
                return box;
            }
            case JsonValueKind.String:
            {
                var box = new TextBox { Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
                box.TextChanged += (_, _) => Commit(row, JsonValue.Create(box.Text));
                row.Refresh = () => Quietly(row, () => box.Text = _get(path) is JsonValue value && value.TryGetValue(out string? text) ? text : "");
                return box;
            }
            default:
            {
                // Arrays and nulls: the JSON itself.
                var box = new TextBox
                {
                    Width = 480,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    AcceptsReturn = true,
                    TextWrapping = TextWrapping.NoWrap,
                    MaxHeight = 220,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    FontFamily = (FontFamily)_resources.FindResource("MonoFont"),
                    FontSize = 12,
                };
                box.TextChanged += (_, _) => Commit(row, box, ParseJson(box.Text), allowNull: box.Text.Trim() == "null");
                row.Refresh = () => Quietly(row, () => box.Text = _get(path)?.ToJsonString(Indented) ?? "null");
                return box;
            }
        }
    }

    // A swatch, which opens the picker, and the four channels, 0 to 1.
    private FrameworkElement ColorEditor(FieldRow row)
    {
        string path = row.Path;
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        var swatch = SwatchBox();
        swatch.MouseLeftButtonUp += (_, _) =>
        {
            if (_get(path) is JsonObject color)
            {
                _picker.Open(swatch, color, picked =>
                {
                    Commit(row, picked);
                    row.Refresh();
                });
            }
        };
        panel.Children.Add(swatch);
        var boxes = new Dictionary<string, TextBox>();
        foreach (string channel in new[] { "r", "g", "b", "a" })
        {
            panel.Children.Add(new TextBlock { Text = channel, Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)_resources.FindResource("SecondaryTextBrush") });
            var box = new TextBox { Width = 72 };
            boxes[channel] = box;
            panel.Children.Add(box);
            box.TextChanged += (_, _) =>
            {
                if (_get(path)?.DeepClone() is not JsonObject color)
                {
                    return;
                }

                var number = SettingsDocument.Number(box.Text, null);
                if (number is not null)
                {
                    color[channel] = number;
                }

                Commit(row, box, number is null ? null : color);
                swatch.Background = ColorPicker.Brush(color);
            };
        }

        row.Refresh = () => Quietly(row, () =>
        {
            var color = _get(path) as JsonObject;
            foreach (var (channel, box) in boxes)
            {
                box.Text = color?[channel]?.ToJsonString() ?? "";
            }

            swatch.Background = ColorPicker.Brush(color);
        });
        return panel;
    }

    // An array of colours as swatches: each opens the picker, which can remove it (but not the last), and + adds one.
    private FrameworkElement PaletteEditor(FieldRow row)
    {
        string path = row.Path;
        var panel = new WrapPanel { MaxWidth = 480, HorizontalAlignment = HorizontalAlignment.Left };
        JsonArray Colors() => _get(path)?.DeepClone() as JsonArray ?? [];

        void Pick(Border swatch, int index)
        {
            if (Colors() is not { } colors || index >= colors.Count || colors[index] is not JsonObject color)
            {
                return;
            }

            _picker.Open(swatch, color, picked =>
            {
                // The swatch stays, since the picker hangs from it.
                var edited = Colors();
                edited[index] = picked;
                Commit(row, edited);
                swatch.Background = ColorPicker.Brush(picked);
                swatch.ToolTip = ColorPicker.Hex(picked);
            }, colors.Count < 2 ? null : () =>
            {
                var edited = Colors();
                edited.RemoveAt(index);
                Commit(row, edited);
                row.Refresh();
            });
        }

        row.Refresh = () =>
        {
            _picker.Close();
            panel.Children.Clear();
            var colors = Colors();
            for (int i = 0; i < colors.Count; i++)
            {
                int index = i;
                var swatch = SwatchBox();
                swatch.Margin = new Thickness(0, 2, 6, 2);
                swatch.Background = ColorPicker.Brush(colors[i] as JsonObject);
                swatch.ToolTip = ColorPicker.Hex(colors[i] as JsonObject);
                swatch.MouseLeftButtonUp += (_, _) => Pick(swatch, index);
                panel.Children.Add(swatch);
            }

            var add = new Button { Content = "+", Padding = new Thickness(7, 0, 7, 1), MinWidth = 0, Height = 22, Margin = new Thickness(0, 2, 0, 2),
                ToolTip = "Add a colour" };
            add.Click += (_, _) =>
            {
                var edited = Colors();
                edited.Add(edited.Count > 0 ? edited[^1]?.DeepClone() : JsonNode.Parse("""{ "r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0 }"""));
                Commit(row, edited);
                row.Refresh();
                Pick((Border)panel.Children[edited.Count - 1], edited.Count - 1);
            };
            panel.Children.Add(add);
        };
        return panel;
    }

    private Border SwatchBox() => new()
    {
        Width = 22,
        Height = 22,
        CornerRadius = new CornerRadius(3),
        BorderThickness = new Thickness(1),
        BorderBrush = (Brush)_resources.FindResource("FieldBorderBrush"),
        Margin = new Thickness(0, 0, 8, 0),
        Cursor = Cursors.Hand,
    };

    private static JsonNode? ParseJson(string text)
    {
        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null;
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
        box.BorderBrush = valid ? (Brush)_resources.FindResource("FieldBorderBrush") : (Brush)_resources.FindResource("ErrorBrush");
        box.ToolTip = valid ? null : "Not a valid value: it isn't saved.";
        if (valid)
        {
            Commit(row, value);
        }
    }

    private static void Quietly(FieldRow row, Action show)
    {
        row.Refreshing = true;
        try
        {
            show();
        }
        finally
        {
            row.Refreshing = false;
        }
    }

}

// An object's header and the fields under it, inner groups' included, with a panel after the header for page-specific
// buttons.
internal sealed class GroupRow(string path, FrameworkElement element, TextBlock label, StackPanel trailing, CheckBox toggle, Action<bool> setOpen)
{
    public string Path { get; } = path;
    public FrameworkElement Element { get; } = element;
    public TextBlock Label { get; } = label;
    public StackPanel Trailing { get; } = trailing;
    public CheckBox Toggle { get; } = toggle;
    public List<FieldRow> Rows { get; } = [];
    public void SetOpen(bool open) => setOpen(open);
}

// One field's row: its label, editor and a panel after the editor for page-specific buttons.
internal sealed class FieldRow(string path, FrameworkElement element, TextBlock label, StackPanel trailing, string searchText)
{
    public string Path { get; } = path;
    public FrameworkElement Element { get; } = element;
    public TextBlock Label { get; } = label;
    public StackPanel Trailing { get; } = trailing;
    public string SearchText { get; } = searchText;
    public bool Visible { get; set; } = true;
    public bool Refreshing { get; set; }

    // An on/off field, which its groups' checkboxes set.
    public bool IsToggle { get; set; }
    public Action Refresh { get; set; } = () => { };
}
