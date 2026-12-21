using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Super.Launcher;

// The "curves" tab: every curve in the tab's files on the left, and the picked one on the right in a CurveEditor.
// Picking a preset writes its name in place of the curve; the curve as first read stays drawn behind, and Revert
// puts its text back.
internal sealed class CurvesPage : ISettingsPage
{
    private readonly SettingsPageContext _context;
    private readonly DockPanel _view = new();
    private readonly StackPanel _list = new() { Margin = new Thickness(0, 8, 8, 16) };
    private readonly ContentControl _body = new();
    private readonly CurveEditor _editor;
    private readonly Dictionary<string, CurveFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<CurveFile> _unsaved = [];
    private readonly Dictionary<(string File, string Pointer), string> _firstRead = [];
    private readonly List<Item> _items = [];
    private readonly List<(TextBlock Header, string File)> _headers = [];
    private readonly DispatcherTimer _save;
    private readonly IBrush _secondary;
    private (string File, string Pointer)? _selected;
    private string _query = "";

    public CurvesPage(SettingsPageContext context)
    {
        _context = context;
        _secondary = FindBrush("SecondaryTextBrush");
        _editor = new CurveEditor(context.Resources, Apply, Revert);
        _save = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => Save());
        _save.Stop();

        if (context.Tab.Note is { } note)
        {
            var text = new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4), Foreground = _secondary };
            DockPanel.SetDock(text, Dock.Top);
            _view.Children.Add(text);
        }

        var columns = new Grid { ColumnDefinitions = { new ColumnDefinition(340, GridUnitType.Pixel), new ColumnDefinition(1, GridUnitType.Star) } };
        columns.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var right = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 8, 0) };
        Grid.SetColumn(right, 1);
        columns.Children.Add(right);
        _view.Children.Add(columns);

        // Another settings tab took the page's place, or the window closed. Leaving the Settings tab itself flushes.
        _view.DetachedFromVisualTree += (_, _) =>
        {
            _editor.Play(false);
            Save();
        };
    }

    public Control View => _view;

    public CurveEditor Editor => _editor;

    public void Shown()
    {
        Save();
        _editor.Play(true);
        var problems = new List<string>();
        foreach (string file in _context.Tab.AllFiles)
        {
            try
            {
                if (!_files.TryGetValue(file, out var open) || open.ChangedOnDisk)
                {
                    _files[file] = CurveFile.Load(_context.Files.FullPath(file), _context.Tab.CurveKeys);
                }
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                _files.Remove(file);
                problems.Add($"{file} couldn't be read: {e.Message}");
            }
        }

        BuildList(problems);
        Select(_selected is { } selected && _items.Any(item => item.Key == selected) ? selected : _items.FirstOrDefault()?.Key);
    }

    public void Flush() => Save();

    public void Filter(string query)
    {
        _query = query.Trim().ToLowerInvariant();
        foreach (var item in _items)
        {
            item.Element.IsVisible = _query == "" || item.SearchText.Contains(_query);
        }

        foreach (var (header, file) in _headers)
        {
            header.IsVisible = _items.Any(item => item.Key.File == file && item.Element.IsVisible);
        }
    }

    private CurveEntry? Current => _selected is { } selected && _files.TryGetValue(selected.File, out var file) ? file.Find(selected.Pointer) : null;

    private IBrush FindBrush(string key) => _context.Resources.ThemeBrush(key);

    private void BuildList(List<string> problems)
    {
        _list.Children.Clear();
        _items.Clear();
        _headers.Clear();
        foreach (string problem in problems)
        {
            _list.Children.Add(new TextBlock { Text = problem, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4), Foreground = FindBrush("WarningBrush") });
        }

        foreach (string file in _context.Tab.AllFiles)
        {
            if (!_files.TryGetValue(file, out var open))
            {
                continue;
            }

            var header = new TextBlock { Text = Path.GetFileName(file) };
            header.ThemeClass("SectionHeader");
            ToolTip.SetTip(header, file);
            _list.Children.Add(header);
            _headers.Add((header, file));
            if (open.Entries.Count == 0)
            {
                _list.Children.Add(new TextBlock { Text = "No curves.", Foreground = _secondary });
            }

            foreach (var entry in open.Entries)
            {
                _firstRead.TryAdd((file, entry.Pointer), entry.Text);
                AddItem(file, entry);
            }
        }

        Filter(_query);
    }

    // A row: the curve small, its place, what's beside it and what it is.
    private void AddItem(string file, CurveEntry entry)
    {
        TextBlock Small(string text) => new() { Text = text, FontSize = 11, Foreground = _secondary, TextTrimming = TextTrimming.CharacterEllipsis };

        var graph = new CurveGraph(_context.Resources, small: true) { Width = 64, Height = 40, Shape = entry.Shape, Margin = new Thickness(0, 0, 10, 0) };
        var summary = Small(entry.Shape.Summary);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = entry.Label, TextTrimming = TextTrimming.CharacterEllipsis } } };
        if (entry.Detail != "")
        {
            text.Children.Add(Small(entry.Detail));
        }

        text.Children.Add(summary);
        DockPanel.SetDock(graph, Dock.Left);
        var element = new Border { Child = new DockPanel { Children = { graph, text } }, Padding = new Thickness(6), CornerRadius = new CornerRadius(4),
            Background = Brushes.Transparent, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand) };
        ToolTip.SetTip(element, $"{entry.Label}\n{entry.Detail}".Trim());
        var item = new Item((file, entry.Pointer), element, graph, summary, $"{entry.Label} {entry.Detail} {entry.Shape.Summary} {file}".ToLowerInvariant());
        var hover = FindBrush("HoverBrush");
        element.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left)
            {
                Select(item.Key);
            }
        };
        element.PointerEntered += (_, _) => element.Background = hover;
        element.PointerExited += (_, _) => element.Background = Brushes.Transparent;
        _items.Add(item);
        _list.Children.Add(element);
    }

    private void Select((string File, string Pointer)? selected)
    {
        _selected = selected;
        var accent = FindBrush("AccentBrush");
        foreach (var item in _items)
        {
            item.Element.BorderBrush = selected == item.Key ? accent : Brushes.Transparent;
        }

        ShowEditor();
    }

    private void ShowEditor()
    {
        if (_selected is { } selected && Current is { } entry)
        {
            _body.Content = _editor.View;
            _editor.Show(selected.File, entry, _firstRead.GetValueOrDefault(selected, entry.Text));
        }
        else
        {
            _body.Content = new TextBlock { Text = _items.Count == 0 ? "These files hold no curves." : "Pick a curve.", Foreground = _secondary,
                Margin = new Thickness(16, 16, 0, 0) };
        }
    }

    private void Revert()
    {
        if (_selected is { } selected && _firstRead.TryGetValue(selected, out string? first))
        {
            Write(first, later: false);
        }
    }

    private void Apply(CurveShape shape, bool later)
    {
        if (_selected is { } selected && _files.TryGetValue(selected.File, out var file))
        {
            Write(file.ToJson(shape), later);
        }
    }

    private void Write(string json, bool later)
    {
        if (_selected is not { } selected || !_files.TryGetValue(selected.File, out var file))
        {
            return;
        }

        // Something else wrote the file: start from what it holds now.
        if (file.ChangedOnDisk && !_unsaved.Contains(file))
        {
            Shown();
            if (_selected != selected || !_files.TryGetValue(selected.File, out file))
            {
                return;
            }
        }

        if (!file.Set(selected.Pointer, json))
        {
            return;
        }

        _unsaved.Add(file);
        _save.Stop();
        if (later)
        {
            _save.Start();
        }
        else
        {
            Save();
        }

        if (file.Find(selected.Pointer) is { } entry && _items.FirstOrDefault(item => item.Key == selected) is { } shown)
        {
            shown.Graph.Shape = entry.Shape;
            shown.Summary.Text = entry.Shape.Summary;
        }

        ShowEditor();
    }

    private void Save()
    {
        _save.Stop();
        foreach (var file in _unsaved.ToList())
        {
            try
            {
                file.Save();
                _unsaved.Remove(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _editor.ShowError($"Couldn't save {file.Path}: {e.Message}");
            }
        }
    }

    // The editor's dot plays while the tab shows; leaving the tab writes what's pending.
    private sealed record Item((string File, string Pointer) Key, Border Element, CurveGraph Graph, TextBlock Summary, string SearchText);
}
