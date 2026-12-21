using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace Super.Launcher;

// A popup that edits one colour ({r, g, b, a}, each 0 to 1): a slider for each channel and the colour as hex. One is
// shared by a form's swatches. A channel is only rewritten when it's changed, so the others keep their text.
internal sealed class ColorPicker
{
    private static readonly string[] Channels = ["r", "g", "b", "a"];

    private readonly Popup _popup = new() { Placement = PlacementMode.BottomEdgeAlignedLeft, IsLightDismissEnabled = true, VerticalOffset = 4 };
    private readonly Dictionary<string, Slider> _sliders = [];
    private readonly Dictionary<string, TextBlock> _values = [];
    private readonly Border _preview = new() { Height = 28, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBox _hex = new() { Width = 96 };
    private readonly Button _remove = new() { Content = "Remove", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8, 0, 0, 0) };
    private readonly IBrush _fieldBorder;
    private readonly IBrush _error;
    private JsonObject _color = [];
    private Action<JsonObject>? _changed;
    private Action? _removed;
    private bool _showing;

    public ColorPicker(Control resources)
    {
        _fieldBorder = resources.ThemeBrush("FieldBorderBrush");
        _error = resources.ThemeBrush("ErrorBrush");
        _preview.BorderBrush = _fieldBorder;
        var secondary = resources.ThemeBrush("SecondaryTextBrush");
        var panel = new StackPanel { Width = 240 };
        panel.Children.Add(_preview);
        foreach (string channel in Channels)
        {
            // Fluent's slider is 32 px high with room for tick marks; WPF's rows are 21 px, with the line's 2 px margins. The
            // video's thin seek bar suits, and unlike there these take the keyboard.
            var slider = new Slider { Minimum = 0, Maximum = 1, SmallChange = 0.01, LargeChange = 0.1, VerticalAlignment = VerticalAlignment.Center, Height = 18, Focusable = true };
            slider.Classes.Add("SeekSlider");
            var value = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = secondary };
            var name = new TextBlock { Text = channel, Width = 16, VerticalAlignment = VerticalAlignment.Center, Foreground = secondary };
            var line = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            DockPanel.SetDock(value, Dock.Right);
            DockPanel.SetDock(name, Dock.Left);
            line.Children.Add(name);
            line.Children.Add(value);
            line.Children.Add(slider);
            panel.Children.Add(line);
            _sliders[channel] = slider;
            _values[channel] = value;
            slider.ValueChanged += (_, _) =>
            {
                if (!_showing)
                {
                    _color[channel] = Number(slider.Value);
                    Show(hex: true);
                    _changed?.Invoke(Copy());
                }
            };
        }

        var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foot.Children.Add(_hex);
        foot.Children.Add(_remove);
        panel.Children.Add(foot);
        ToolTip.SetTip(_hex, "#RRGGBB or #RRGGBBAA");
        _hex.WhenTextChanges(HexTyped);
        _remove.Click += (_, _) =>
        {
            var removed = _removed;
            Close();
            removed?.Invoke();
        };
        var accent = resources.ThemeBrush("AccentBrush");
        _popup.Child = new Border
        {
            // The sliders take the launcher's accent in place of Fluent's blue.
            Resources =
            {
                ["SliderThumbBackground"] = accent,
                ["SliderThumbBackgroundPointerOver"] = resources.ThemeBrush("AccentHoverBrush"),
                ["SliderThumbBackgroundPressed"] = resources.ThemeBrush("AccentPressedBrush"),
                ["SliderTrackValueFill"] = accent,
                ["SliderTrackValueFillPointerOver"] = accent,
                ["SliderTrackValueFillPressed"] = accent,
                ["SliderTrackFill"] = resources.ThemeBrush("FieldBorderBrush"),
                ["SliderTrackFillPointerOver"] = resources.ThemeBrush("FieldBorderBrush"),
                ["SliderTrackFillPressed"] = resources.ThemeBrush("FieldBorderBrush"),
            },
            Child = panel,
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Background = resources.ThemeBrush("PanelBrush"),
            BorderBrush = resources.ThemeBrush("PanelBorderBrush"),
        };
        _popup.Closed += (_, _) =>
        {
            _changed = null;
            _removed = null;
        };
    }

    // The popup, which the form holds in its tree: a popup outside the tree has nothing to hang from.
    public Popup Popup => _popup;

    public bool IsOpen => _popup.IsOpen;

    // Opens under target on a copy of color. changed gets each new colour; removed, when given, adds a Remove button.
    public void Open(Control target, JsonObject color, Action<JsonObject> changed, Action? removed = null)
    {
        Close();
        _color = (JsonObject)color.DeepClone();
        _changed = changed;
        _removed = removed;
        _remove.IsVisible = removed is not null;
        Show(hex: true);
        _popup.PlacementTarget = target;
        _popup.IsOpen = true;
    }

    public void Close() => _popup.IsOpen = false;

    public static IBrush Brush(JsonObject? color) => Theme.Frozen(Color.FromArgb(Byte(color, "a"), Byte(color, "r"), Byte(color, "g"), Byte(color, "b")));

    public static string Hex(JsonObject? color) => $"#{Byte(color, "r"):X2}{Byte(color, "g"):X2}{Byte(color, "b"):X2}{Byte(color, "a"):X2}";

    // The channels hex names, 0 to 255 in r, g, b, a order (a is 255 when left out), or null when it isn't a colour.
    public static byte[]? ParseHex(string text)
    {
        text = text.Trim().TrimStart('#');
        if (text.Length is not (6 or 8) || !uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
        {
            return null;
        }

        if (text.Length == 6)
        {
            value = (value << 8) | 0xFF;
        }

        return [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }

    // color with the channels of bytes that differ from its own replaced, so an unchanged channel keeps its text.
    public static JsonObject WithBytes(JsonObject color, byte[] bytes)
    {
        var result = (JsonObject)color.DeepClone();
        for (int i = 0; i < Channels.Length; i++)
        {
            if (Byte(result, Channels[i]) != bytes[i])
            {
                result[Channels[i]] = Number(bytes[i] / 255.0);
            }
        }

        return result;
    }

    private static byte Byte(JsonObject? color, string channel) => (byte)Math.Clamp(Math.Round(Part(color, channel) * 255), 0, 255);

    private static double Part(JsonObject? color, string channel) =>
        color?[channel] is JsonValue value && value.TryGetValue(out double part) ? part : 0;

    // Four decimals, and always a decimal point: the game reads a float.
    private static JsonNode Number(double value) => JsonNode.Parse(Math.Round(value, 4).ToString("0.0###", CultureInfo.InvariantCulture))!;

    private JsonObject Copy() => (JsonObject)_color.DeepClone();

    private void HexTyped()
    {
        if (_showing)
        {
            return;
        }

        var bytes = ParseHex(_hex.Text ?? "");
        MarkHex(bytes is null);
        if (bytes is not null)
        {
            _color = WithBytes(_color, bytes);
            Show(hex: false);
            _changed?.Invoke(Copy());
        }
    }

    // An invalid hex marks the box; a valid one gives its own border back, which the focus and hover styles then colour.
    private void MarkHex(bool invalid)
    {
        if (invalid)
        {
            _hex.BorderBrush = _error;
        }
        else
        {
            _hex.ClearValue(TemplatedControl.BorderBrushProperty);
        }
    }

    // hex is false while the hex box is being typed in, so the text isn't replaced under the caret.
    private void Show(bool hex)
    {
        _showing = true;
        foreach (string channel in Channels)
        {
            _sliders[channel].Value = Part(_color, channel);
            _values[channel].Text = Part(_color, channel).ToString("0.###", CultureInfo.InvariantCulture);
        }

        if (hex)
        {
            _hex.Text = Hex(_color);
            MarkHex(false);
        }

        _preview.Background = Brush(_color);
        _showing = false;
    }
}
