using System.Windows;
using System.Windows.Controls;

namespace Super.Launcher;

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
    private Action _show = () => { };

    public string Path { get; } = path;
    public FrameworkElement Element { get; } = element;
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
