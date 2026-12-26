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

// A form's editors, one per kind of value. Each shows the value through row.ShowsWith and writes it through commit.
internal sealed class FieldEditors(SettingsProfile profile, Func<string, JsonNode?> get, Action<FieldRow, JsonNode?> commit, Control resources)
{
    private const string NumberTip = "Replace the value with *2 to double it, then press Enter or Tab.";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly IBrush _error = resources.ThemeBrush("ErrorBrush");

    // One for every swatch of the form.
    public ColorPicker Picker { get; } = new(resources);

    public Control Make(FieldRow row, JsonNode? shape)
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
            JsonValueKind.String when profile.ChoicesFor(row.Path) is { } choices => ChoiceEditor(row, choices),
            JsonValueKind.String => StringEditor(row),
            _ => JsonEditor(row),
        };
    }

    private string Text(string path) => get(path).AsText() ?? "";

    private CheckBox BoolEditor(FieldRow row)
    {
        var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
        box.IsCheckedChanged += (_, _) =>
        {
            if (box.IsChecked is { } on)
            {
                commit(row, JsonValue.Create(on));
            }
        };
        row.IsToggle = true;
        row.ShowsWith(() => box.IsChecked = get(row.Path).IsTrue());
        return box;
    }

    private TextBox NumberEditor(FieldRow row)
    {
        var box = NumberBox(140, () => get(row.Path), (editor, value) => CommitText(row, editor, value));
        row.ShowsWith(() => box.Text = get(row.Path)?.ToJsonString() ?? "");
        return box;
    }

    // A box for a number. typed gets the number, or null when the text isn't one.
    private TextBox NumberBox(double width, Func<JsonNode?> current, Action<TextBox, JsonNode?> typed)
    {
        var box = new TextBox { Width = width, HorizontalAlignment = HorizontalAlignment.Left };
        ToolTip.SetTip(box, NumberTip);
        box.WhenTextChanges(() =>
        {
            string text = box.Text ?? "";
            if (text.TrimStart().StartsWith('*'))
            {
                box.MarkValid(true, _error);
                ToolTip.SetTip(box, NumberTip);
                return;
            }

            var value = SettingsDocument.Number(text, current());
            typed(box, value);
            if (value is not null)
            {
                ToolTip.SetTip(box, NumberTip);
            }
        });

        bool ApplyMultiplier()
        {
            string text = (box.Text ?? "").TrimStart();
            if (!text.StartsWith('*'))
            {
                return false;
            }

            if (SettingsDocument.MultiplyNumber(text[1..], current()) is { } value)
            {
                box.Text = value.ToJsonString();
                box.CaretIndex = box.Text.Length;
            }
            else
            {
                typed(box, null);
            }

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
                commit(row, JsonValue.Create(choice));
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
        box.WhenTextChanges(() => commit(row, JsonValue.Create(box.Text ?? "")));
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
            FontFamily = resources.ThemeFont("MonoFont"),
            FontWeight = Theme.MonoWeight,
            FontSize = 12,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        box.WhenTextChanges(() =>
        {
            string text = box.Text ?? "";
            CommitText(row, box, ParseJson(text), allowNull: text.Trim() == "null");
        });
        row.ShowsWith(() => box.Text = get(row.Path)?.ToJsonString(Indented) ?? "null");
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
                Foreground = resources.ThemeBrush("SecondaryTextBrush"),
            });
            var box = NumberBox(64, () => get(row.Path) is JsonArray values && index < values.Count ? values[index] : null,
                (editor, number) =>
                {
                    if (number is null)
                    {
                        CommitText(row, editor, null);
                    }
                    else if (get(row.Path)?.DeepClone() is JsonArray values && index < values.Count)
                    {
                        values[index] = number;
                        CommitText(row, editor, values);
                    }
                });
            boxes[i] = box;
            panel.Children.Add(box);
        }

        row.ShowsWith(() =>
        {
            var values = get(row.Path) as JsonArray;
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
            Picker.Close();
            holder.Content = Swatch(get(row.Path) as JsonObject, swatch =>
            {
                if (get(row.Path) is JsonObject color)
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
        JsonArray Colors() => get(row.Path)?.DeepClone() as JsonArray ?? [];

        // A copy of the palette, changed by edit.
        JsonArray Edited(Action<JsonArray> edit)
        {
            var colors = Colors();
            edit(colors);
            return colors;
        }

        void PickAt(Border swatch, int index)
        {
            var colors = Colors();
            if (index >= colors.Count || colors[index] is not JsonObject color)
            {
                return;
            }

            Pick(row, swatch, color, picked => Edited(edited => edited[index] = picked), colors.Count < 2 ? null : () =>
            {
                commit(row, Edited(edited => edited.RemoveAt(index)));
                row.Refresh();
            });
        }

        row.ShowsWith(() =>
        {
            Picker.Close();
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
                commit(row, added);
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
        Picker.Open(swatch, color, picked =>
        {
            commit(row, value(picked));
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
            BorderBrush = resources.ThemeBrush("FieldBorderBrush"),
            Margin = new Thickness(0, 2, 6, 2),
        };
        Show(swatch, color);
        swatch.WhenClicked(() => clicked(swatch));
        return swatch;
    }

    private static void Show(Border swatch, JsonObject? color)
    {
        swatch.Background = ColorPicker.Brush(color);
        ToolTip.SetTip(swatch, ColorPicker.Hex(color));
    }

    // Typed text: invalid text marks the box and isn't written.
    private void CommitText(FieldRow row, TextBox box, JsonNode? value, bool allowNull = false)
    {
        bool valid = value is not null || allowNull;
        box.MarkValid(valid, _error);
        ToolTip.SetTip(box, valid ? null : "Not a valid value: it isn't saved.");
        if (valid)
        {
            commit(row, value);
        }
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
