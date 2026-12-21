using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Super.Launcher;

// The right side of the Curves tab: the picked curve as a graph over a gallery of presets (Super's easings, as
// easings.net shows them), with the options a preset takes. It shows a curve and says what was picked; the page
// writes it.
internal sealed class CurveEditor
{
    private const double PlaySeconds = 1.5;
    private const double HoldBefore = 0.35;
    private const double HoldAfter = 0.65;

    private readonly Control _resources;
    private readonly Action<CurveShape, bool> _apply;
    private readonly StackPanel _view = new() { Margin = new Thickness(16, 8, 0, 16) };
    private readonly TextBlock _title = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _where = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
    private readonly TextBlock _value = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
    private readonly Button _revert = new() { Content = "Revert", VerticalAlignment = VerticalAlignment.Top };
    private readonly CheckBox _return = new() { Content = "There and back", VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _wobble = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 0, 0) };
    private readonly Slider _swings;
    private readonly Slider _decay;
    private readonly CurveGraph _graph;
    private readonly Dictionary<string, (Border Tile, CurveGraph Graph)> _tiles = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _frames;
    private readonly IBrush _secondary;
    private readonly IBrush _selected;
    private CurveShape? _shape;
    private bool _showing;
    private bool _seen;

    // apply is told the shape picked, and whether to write it only once it rests (a slider being dragged).
    public CurveEditor(Control resources, Action<CurveShape, bool> apply, Action revert)
    {
        _resources = resources;
        _apply = apply;
        _secondary = resources.ThemeBrush("SecondaryTextBrush");
        _selected = resources.ThemeBrush("AccentBrush");
        _graph = new CurveGraph(resources, small: false) { Height = 260, Margin = new Thickness(0, 10, 0, 10) };
        _where.Foreground = _secondary;
        _value.Foreground = _secondary;
        ToolTip.SetTip(_revert, "Puts back the curve as this tab first read it.");
        ToolTip.SetTip(_return, "Plays the preset up to its end by halfway, then mirrored back down to where it started.");

        var titles = new StackPanel { Margin = new Thickness(0, 0, 12, 0), Children = { _title, _where, _value } };
        DockPanel.SetDock(_revert, Dock.Right);
        _view.Children.Add(new DockPanel { Children = { _revert, titles } });
        _view.Children.Add(_graph);

        _swings = AddSlider("Swings", 0.5, 8, CurveShape.DefaultSwings, null);
        _decay = AddSlider("Decay", 0, 10, CurveShape.DefaultDecay, new Thickness(12, 0, 10, 0));
        _view.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { _return, _wobble } });

        var presets = new TextBlock { Text = "PRESETS" };
        presets.ThemeClass("SectionHeader");
        _view.Children.Add(presets);
        var tiles = new WrapPanel();
        foreach (string preset in CurveEasing.Presets)
        {
            tiles.Children.Add(Tile(preset));
        }

        _view.Children.Add(tiles);

        _revert.Click += (_, _) => revert();
        _return.IsCheckedChanged += (_, _) => ReturnChanged();
        _swings.ValueChanged += (_, _) => WobbleChanged();
        _decay.ValueChanged += (_, _) => WobbleChanged();
        _frames = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => OnFrame());
        _frames.Stop();
    }

    public Control View => _view;

    public CurveGraph Graph => _graph;

    // The curve at entry in file, and how it was first read, drawn behind when it has changed since.
    public void Show(string file, CurveEntry entry, string first)
    {
        var shape = entry.Shape;
        bool changed = first != entry.Text;
        var before = changed ? CurveShape.Parse(first) : null;
        _shape = shape;
        _title.Text = entry.Label;
        _where.Text = string.Join(" · ", new[] { file, entry.Key, entry.Detail }.Where(part => part != ""));
        _where.Foreground = _secondary;
        _value.Text = before is not null ? $"{shape.Summary} (was {before.Summary})" : shape.Summary;
        _graph.Shape = shape;
        _graph.Before = before;
        _revert.IsEnabled = changed;

        // The options take the curve's own, without that counting as picking them.
        _showing = true;
        if (shape.Preset is not null && !shape.IsWobble)
        {
            _return.IsChecked = shape.Return;
        }

        if (shape.IsWobble)
        {
            _swings.Value = shape.Swings;
            _decay.Value = shape.Decay;
        }

        _showing = false;
        _wobble.IsVisible = shape.IsWobble;
        ShowOptions();
        foreach (var (preset, (tile, _)) in _tiles)
        {
            tile.BorderBrush = preset == shape.Preset ? _selected : Brushes.Transparent;
        }
    }

    public void ShowError(string message)
    {
        _where.Text = message;
        _where.Foreground = _resources.ThemeBrush("ErrorBrush");
    }

    public bool Playing => _frames.IsEnabled;

    // The dot runs along the curve, waits, and starts again, while the tab shows.
    public void Play(bool play)
    {
        _seen = false;
        if (play == _frames.IsEnabled)
        {
            return;
        }

        if (play)
        {
            _frames.Start();
        }
        else
        {
            _frames.Stop();
        }
    }

    // A labelled slider in the wobble options, with its number beside it.
    private Slider AddSlider(string label, double minimum, double maximum, double value, Thickness? labelMargin)
    {
        var name = new TextBlock { Text = label };
        name.ThemeClass("FieldLabel");
        if (labelMargin is { } margin)
        {
            name.Margin = margin;
        }

        var slider = new Slider { Minimum = minimum, Maximum = maximum, TickFrequency = 0.5, IsSnapToTickEnabled = true, Width = 140,
            VerticalAlignment = VerticalAlignment.Center, Value = value };
        var number = new TextBlock { Width = 30, VerticalAlignment = VerticalAlignment.Center, Text = slider.Value.ToString("0.#") };
        slider.ValueChanged += (_, _) => number.Text = slider.Value.ToString("0.#");
        _wobble.Children.Add(name);
        _wobble.Children.Add(slider);
        _wobble.Children.Add(number);
        return slider;
    }

    private Border Tile(string preset)
    {
        var graph = new CurveGraph(_resources, small: true) { Height = 46, Shape = CurveShape.Of(preset) };
        var name = new TextBlock { Text = preset, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        string toolTip = preset switch
        {
            CurveEasing.Linear => "The same speed all the way.",
            CurveEasing.Spring => "Shoots a little past the end and settles, like a damped spring.",
            CurveEasing.Wobble => "Swings around the start and dies away. It ends where it began.",
            _ => CurveEasing.EasingsNetName(preset) + " on easings.net",
        };
        var tile = new Border { Child = new StackPanel { Children = { graph, name } }, Width = 108, Margin = new Thickness(0, 0, 8, 8),
            Padding = new Thickness(6), CornerRadius = new CornerRadius(4), Background = _resources.ThemeBrush("FieldBrush"),
            BorderThickness = new Thickness(1.5), BorderBrush = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand) };
        ToolTip.SetTip(tile, toolTip);
        tile.PointerEntered += (_, _) => _graph.Preview = _shape is null ? null : Picked(preset);
        tile.PointerExited += (_, _) => _graph.Preview = null;
        tile.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left)
            {
                return;
            }

            _graph.Preview = null;
            _apply(Picked(preset), false);
        };
        _tiles[preset] = (tile, graph);
        return tile;
    }

    // The preset with the options as they're set now.
    private CurveShape Picked(string preset) => CurveShape.Of(preset, _return.IsChecked == true, _swings.Value, _decay.Value);

    // The tiles drawn with the options.
    private void ShowOptions()
    {
        foreach (var (preset, (_, graph)) in _tiles)
        {
            graph.Shape = Picked(preset);
        }
    }

    private void ReturnChanged()
    {
        ShowOptions();
        if (!_showing && _shape is { Preset: { } preset, IsWobble: false })
        {
            _apply(Picked(preset), false);
        }
    }

    private void WobbleChanged()
    {
        ShowOptions();
        if (!_showing && _shape is { IsWobble: true })
        {
            // A slider being dragged changes many times a second: the file is written once it rests.
            _apply(Picked(CurveEasing.Wobble), true);
        }
    }

    private void OnFrame()
    {
        // Avalonia raises nothing when a parent is hidden, so the frames look for it. One can come before the page's first
        // layout, when it isn't on screen yet.
        if (!_view.IsEffectivelyVisible || !_view.IsAttachedToVisualTree())
        {
            if (_seen)
            {
                Play(false);
            }

            return;
        }

        _seen = true;
        double phase = _clock.Elapsed.TotalSeconds % (HoldBefore + PlaySeconds + HoldAfter);
        _graph.Dot = Math.Clamp((phase - HoldBefore) / PlaySeconds, 0, 1);
    }
}
