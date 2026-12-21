using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Super.Launcher;

// A search box at the top of a combo box's drop-down: it takes the focus when the list opens, and what is typed filters
// the items. Enter picks the first item left. Closing clears the search, and while it filters the selection doesn't
// change: Filtering is true then, so a SelectionChanged handler can skip it.
public sealed class ComboSearch
{
    private readonly ComboBox _box;
    private readonly Func<object, string, bool> _matches;
    private readonly TextBox _search = new() { Margin = new Thickness(0, 0, 0, 3) };
    private readonly TextBlock _hint = new()
    {
        IsHitTestVisible = false, Margin = new Thickness(9, 0, 0, 3), VerticalAlignment = VerticalAlignment.Center,
    };
    private object? _selectedBeforeSearch;

    // matches(item, query) is whether the item stays for that query; it isn't asked with an empty one.
    public ComboSearch(ComboBox box, string hint, Func<object, string, bool> matches)
    {
        _box = box;
        _matches = matches;
        _hint.Text = hint;
        _hint.Foreground = (Brush)Application.Current.FindResource("SecondaryTextBrush");
        System.Windows.Automation.AutomationProperties.SetName(_search, hint);

        box.ApplyTemplate();
        if (box.Template.FindName("PART_Popup", box) is Popup { Child: Border { Child: UIElement list } border })
        {
            border.Child = null;
            var search = new Grid { Children = { _search, _hint } };
            DockPanel.SetDock(search, Dock.Top);
            border.Child = new DockPanel { Children = { search, list } };
        }

        box.DropDownOpened += OnOpened;
        box.DropDownClosed += OnClosed;
        _search.TextChanged += (_, _) => Filter();
        _search.PreviewKeyDown += OnSearchKey;
    }

    public bool Filtering { get; private set; }

    private void OnOpened(object? sender, EventArgs e)
    {
        _selectedBeforeSearch = _box.SelectedItem;
        _search.Clear();
        // After the popup has opened, or the focus goes nowhere.
        _box.Dispatcher.BeginInvoke(() => _search.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _search.Clear();
        Filtering = true;
        _box.Items.Filter = null;
        if (_box.SelectedItem is null)
        {
            _box.SelectedItem = _selectedBeforeSearch;
        }

        Filtering = false;
    }

    private void Filter()
    {
        string query = _search.Text.Trim();
        _hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Filtering = true;
        _box.Items.Filter = query.Length == 0 ? null : item => _matches(item, query);
        Filtering = false;
    }

    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _box.Items.Count > 0)
        {
            _box.SelectedItem = _box.Items[0];
            _box.IsDropDownOpen = false;
            e.Handled = true;
        }
    }
}
