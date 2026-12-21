using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Super.Launcher;

// The form's editors, one per kind of value. Each shows the value through row.ShowsWith and writes it through Commit.
internal sealed partial class SettingsForm
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private Control MakeEditor(FieldRow row, JsonNode? shape)
    {
        if (SettingsDocument.IsColor(shape))
        {
            return ColorEditor(row);
        }

        if (SettingsDocument.IsPalette(shape))
        {
            return PaletteEditor(row);
        }

        if (SettingsDocument.IsVector(shape))
        {
            return VectorEditor(row, ((JsonArray)shape!).Count);
        }

        return shape?.GetValueKind() switch
        {
            JsonValueKind.True or JsonValueKind.False => BoolEditor(row),
            JsonValueKind.Number => NumberEditor(row),
            JsonValueKind.String when _profile.ChoicesFor(row.Path) is { } choices => ChoiceEditor(row, choices),
            JsonValueKind.String => StringEditor(row),
            _ => JsonEditor(row),
        };
    }

    private string Text(string path) => _get(path) is JsonValue value && value.TryGetValue(out string? text) ? text : "";

    private CheckBox BoolEditor(FieldRow row)
    {
        var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
        box.IsCheckedChanged += (_, _) =>
        {
            if (box.IsChecked is { } on)
            {
                Commit(row, JsonValue.Create(on));
            }
        };
        row.IsToggle = true;
        row.ShowsWith(() => box.IsChecked = IsOn(row.Path));
        return box;
    }

    private TextBox NumberEditor(FieldRow row)
    {
        var box = NumberBox(140, () => _get(row.Path), (editor, value) => Commit(row, editor, value));
        row.ShowsWith(() => box.Text = _get(row.Path)?.ToJsonString() ?? "");
        return box;
    }

    private TextBox NumberBox(double width, Func<JsonNode?> current, Action<TextBox, JsonNode?> commit)
    {
        const string tip = "Replace the value with *2 to double it, then press Enter or Tab.";
        var box = new TextBox { Width = width, HorizontalAlignment = HorizontalAlignment.Left };
        ToolTip.SetTip(box, tip);
        box.WhenTextChanges(() =>
        {
            string text = box.Text ?? "";
            if (text.TrimStart().StartsWith('*'))
            {
                Mark(box, true);
                ToolTip.SetTip(box, tip);
                return;
            }

            var value = SettingsDocument.Number(text, current());
            commit(box, value);
            if (value is not null)
            {
                ToolTip.SetTip(box, tip);
            }
        });

        bool ApplyMultiplier()
        {
            string text = (box.Text ?? "").TrimStart();
            if (!text.StartsWith('*'))
            {
                return false;
            }

            var value = SettingsDocument.MultiplyNumber(text[1..], current());
            if (value is null)
            {
                commit(box, null);
                return true;
            }

            box.Text = value.ToJsonString();
            box.CaretIndex = box.Text.Length;
            return true;
        }

        // Tunnelling, to see Enter before the box does.
        box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && ApplyMultiplier())
            {
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        box.LostFocus += (_, _) => ApplyMultiplier();
        return box;
    }

    private ComboBox ChoiceEditor(FieldRow row, string[] choices)
    {
        var box = new ComboBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is string choice)
            {
                Commit(row, JsonValue.Create(choice));
            }
        };
        row.ShowsWith(() =>
        {
            string current = Text(row.Path);
            box.ItemsSource = choices.Contains(current) ? choices : [current, .. choices];
            box.SelectedItem = current;
        });
        return box;
    }

    private TextBox StringEditor(FieldRow row)
    {
        var box = new TextBox { Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
        box.WhenTextChanges(() => Commit(row, JsonValue.Create(box.Text ?? "")));
        row.ShowsWith(() => box.Text = Text(row.Path));
        return box;
    }

    // Arrays and nulls: the JSON itself.
    private TextBox JsonEditor(FieldRow row)
    {
        var box = new TextBox
        {
            Width = 480,
            HorizontalAlignment = HorizontalAlignment.Left,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            MaxHeight = 220,
            FontFamily = _resources.ThemeFont("MonoFont"),
            FontWeight = Theme.MonoWeight,
            FontSize = 12,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        box.WhenTextChanges(() =>
        {
            string text = box.Text ?? "";
            Commit(row, box, ParseJson(text), allowNull: text.Trim() == "null");
        });
        row.ShowsWith(() => box.Text = _get(row.Path)?.ToJsonString(Indented) ?? "null");
        return box;
    }

    // A short array of numbers as a row of boxes labelled X, Y, Z and W, as Unity shows a vector.
    private StackPanel VectorEditor(FieldRow row, int count)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        var boxes = new TextBox[count];
        for (int i = 0; i < count; i++)
        {
            int index = i;
            panel.Children.Add(new TextBlock
            {
                Text = "XYZW"[i].ToString(),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(i == 0 ? 0 : 12, 0, 6, 0),
                Foreground = Brush("SecondaryTextBrush"),
            });
            var box = NumberBox(64, () => _get(row.Path) is JsonArray values && index < values.Count ? values[index] : null,
                (editor, number) =>
                {
                    if (number is null)
                    {
                        Commit(row, editor, null);
                    }
                    else if (_get(row.Path)?.DeepClone() is JsonArray values && index < values.Count)
                    {
                        values[index] = number;
                        Commit(row, editor, values);
                    }
                });
            boxes[i] = box;
            panel.Children.Add(box);
        }

        row.ShowsWith(() =>
        {
            var values = _get(row.Path) as JsonArray;
            for (int i = 0; i < count; i++)
            {
                boxes[i].Text = values is not null && i < values.Count ? values[i]?.ToJsonString() ?? "" : "";
            }
        });
        return panel;
    }

    // One swatch, which opens the picker.
    private ContentControl ColorEditor(FieldRow row)
    {
        var holder = new ContentControl { HorizontalAlignment = HorizontalAlignment.Left };
        row.ShowsWith(() =>
        {
            _picker.Close();
            holder.Content = Swatch(_get(row.Path) as JsonObject, swatch =>
            {
                if (_get(row.Path) is JsonObject color)
                {
                    Pick(row, swatch, color, picked => picked);
                }
            });
        });
        return holder;
    }

    // An array of colours as swatches: each opens the picker, which can remove it (but not the last), and + adds one.
    private WrapPanel PaletteEditor(FieldRow row)
    {
        var panel = new WrapPanel { MaxWidth = 480, HorizontalAlignment = HorizontalAlignment.Left };
        JsonArray Colors() => _get(row.Path)?.DeepClone() as JsonArray ?? [];

        // A copy of the palette, changed by edit.
        JsonArray Edited(Action<JsonArray> edit)
        {
            var colors = Colors();
            edit(colors);
            return colors;
        }

        void PickAt(Border swatch, int index)
        {
            if (Colors() is not { } colors || index >= colors.Count || colors[index] is not JsonObject color)
            {
                return;
            }

            Pick(row, swatch, color, picked => Edited(edited => edited[index] = picked), colors.Count < 2 ? null : () =>
            {
                Commit(row, Edited(edited => edited.RemoveAt(index)));
                row.Refresh();
            });
        }

        row.ShowsWith(() =>
        {
            _picker.Close();
            panel.Children.Clear();
            var colors = Colors();
            for (int i = 0; i < colors.Count; i++)
            {
                int index = i;
                panel.Children.Add(Swatch(colors[i] as JsonObject, swatch => PickAt(swatch, index)));
            }

            var add = new Button { Content = "+", Padding = new Thickness(7, 0, 7, 1), MinWidth = 0, Height = 22, Margin = new Thickness(0, 2, 0, 2),
                VerticalContentAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(add, "Add a colour");
            AutomationProperties.SetName(add, "Add a colour");
            add.Click += (_, _) =>
            {
                var added = Edited(edited => edited.Add(edited.Count > 0 ? edited[^1]?.DeepClone() : JsonNode.Parse("""{ "r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0 }""")));
                Commit(row, added);
                row.Refresh();

                // The new swatch needs its place before the popup can hang from it.
                int last = added.Count - 1;
                Dispatcher.UIThread.Post(() =>
                {
                    if (last < panel.Children.Count - 1 && panel.Children[last] is Border fresh)
                    {
                        PickAt(fresh, last);
                    }
                }, DispatcherPriority.Background);
            };
            panel.Children.Add(add);
        });
        return panel;
    }

    // Opens the picker on swatch: each colour picked is written as value makes it into the field's value. The swatch
    // stays, since the picker hangs from it.
    private void Pick(FieldRow row, Border swatch, JsonObject color, Func<JsonObject, JsonNode> value, Action? removed = null) =>
        _picker.Open(swatch, color, picked =>
        {
            Commit(row, value(picked));
            Show(swatch, picked);
        }, removed);

    // A colour's swatch, with its hex as the tooltip. Clicking it calls clicked with the swatch.
    private Border Swatch(JsonObject? color, Action<Border> clicked)
    {
        var swatch = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(1),
            BorderBrush = Brush("FieldBorderBrush"),
            Margin = new Thickness(0, 2, 6, 2),
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        Show(swatch, color);
        swatch.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left)
            {
                clicked(swatch);
            }
        };
        return swatch;
    }

    private static void Show(Border swatch, JsonObject? color)
    {
        swatch.Background = ColorPicker.Brush(color);
        ToolTip.SetTip(swatch, ColorPicker.Hex(color));
    }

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
}
