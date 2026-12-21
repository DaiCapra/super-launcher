using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Super.Launcher;

// An object's header and the fields under it, inner groups' included, with a panel after the header for page-specific
// buttons.
internal sealed class GroupRow(string path, Control element, TextBlock label, StackPanel trailing, CheckBox toggle, Action<bool> setOpen)
{
    public string Path { get; } = path;
    public Control Element { get; } = element;
    public TextBlock Label { get; } = label;
    public StackPanel Trailing { get; } = trailing;
    public CheckBox Toggle { get; } = toggle;
    public List<FieldRow> Rows { get; } = [];
    public void SetOpen(bool open) => setOpen(open);
}

// One field's row: its label, editor and a panel after the editor for page-specific buttons.
internal sealed class FieldRow(string path, Control element, TextBlock label, StackPanel trailing, string searchText)
{
    private Action _show = () => { };

    public string Path { get; } = path;
    public Control Element { get; } = element;
    public TextBlock Label { get; } = label;
    public StackPanel Trailing { get; } = trailing;
    public string SearchText { get; } = searchText;
    public bool Visible { get; set; } = true;

    // Set while the editor shows the value, so its change events don't write it back.
    public bool Refreshing { get; private set; }

    // An on/off field, which its groups' checkboxes set.
    public bool IsToggle { get; set; }

    // How the editor shows the current value.
    public void ShowsWith(Action show) => _show = show;

    public void Refresh()
    {
        Refreshing = true;
        try
        {
            _show();
        }
        finally
        {
            Refreshing = false;
        }
    }
}

internal static class TextBoxExtensions
{
    // Marks a box whose text isn't valid. A valid one gets its own border back, which the focus and hover styles colour.
    public static void MarkValid(this TextBox box, bool valid, IBrush error)
    {
        if (valid)
        {
            box.ClearValue(TemplatedControl.BorderBrushProperty);
        }
        else
        {
            box.BorderBrush = error;
        }
    }

    // Calls changed as soon as the box's text changes, typed or set. The TextChanged event comes later, after the
    // caller may have moved on (a form's Refresh would already be over), so the property itself is watched.
    public static void WhenTextChanges(this TextBox box, Action changed) =>
        box.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                changed();
            }
        };
}
