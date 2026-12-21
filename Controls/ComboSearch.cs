using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;

namespace Super.Launcher;

// A search box at the top of a combo box's drop-down: it takes the focus when the list opens, and what is typed filters
// the items. Enter picks the first item left. Closing clears the search, and while it filters the selection doesn't
// change: Filtering is true then, so a SelectionChanged handler can skip it.
//
// An Avalonia combo box has no item filter, so the search swaps the box's ItemsSource for the matching items and puts
// the full list back when the drop-down closes.
public sealed class ComboSearch
{
    private readonly ComboBox _box;
    private readonly Func<object, string, bool> _matches;
    private readonly TextBox _search = new() { Margin = new Thickness(0, 0, 0, 3) };
    private readonly TextBlock _hint = new()
    {
        IsHitTestVisible = false, Margin = new Thickness(9, 0, 0, 3), VerticalAlignment = VerticalAlignment.Center,
    };
    private List<object> _all = [];
    private object? _selectedBeforeSearch;
    private bool _open;

    // matches(item, query) is whether the item stays for that query; it isn't asked with an empty one.
    public ComboSearch(ComboBox box, string hint, Func<object, string, bool> matches)
    {
        _box = box;
        _matches = matches;
        _hint.Text = hint;
        _hint.Bind(TextBlock.ForegroundProperty, _hint.GetResourceObservable("SecondaryTextBrush"));
        AutomationProperties.SetName(_search, hint);

        // The template is there only once the box has one; its popup holds a border around the list.
        box.TemplateApplied += (_, e) => Install(e);
        box.DropDownOpened += OnOpened;
        box.DropDownClosed += OnClosed;
        _search.TextChanged += (_, _) => Filter();
        _search.AddHandler(InputElement.KeyDownEvent, OnSearchKeyTunnel, RoutingStrategies.Tunnel);
        _search.KeyDown += OnSearchKey;
    }

    public bool Filtering { get; private set; }

    // The search box, for tests.
    internal TextBox SearchBox => _search;

    private void Install(TemplateAppliedEventArgs e)
    {
        if (e.NameScope.Find<Popup>("PART_Popup") is { Child: Border { Child: Control list } border })
        {
            border.Child = null;
            var search = new Grid { Children = { _search, _hint } };
            DockPanel.SetDock(search, Dock.Top);
            border.Child = new DockPanel { Children = { search, list } };
        }
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        _search.Clear();
        _hint.IsVisible = true;
        _open = true;
        _all = _box.ItemsSource?.Cast<object>().ToList() ?? [];
        _selectedBeforeSearch = _box.SelectedItem;
        // After the popup has opened, or the focus goes nowhere.
        Dispatcher.UIThread.Post(() => _search.Focus(), DispatcherPriority.Input);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (!_open)
        {
            return;
        }

        var picked = _box.SelectedItem ?? _selectedBeforeSearch;
        _open = false;
        _search.Clear();
        _hint.IsVisible = true;
        Filtering = true;
        _box.ItemsSource = _all;
        _box.SelectedItem = picked;
        Filtering = false;
    }

    private void Filter()
    {
        if (!_open)
        {
            return;
        }

        string query = _search.Text?.Trim() ?? "";
        _hint.IsVisible = string.IsNullOrEmpty(_search.Text);
        Filtering = true;
        _box.ItemsSource = query.Length == 0 ? _all : _all.Where(item => _matches(item, query)).ToList();
        // The selection is gone with the old list; the unfiltered one gets it back.
        if (query.Length == 0)
        {
            _box.SelectedItem = _selectedBeforeSearch;
        }

        Filtering = false;
    }

    // Before the text box sees Enter: it is no new line, and the combo box must not pick the highlighted item instead.
    private void OnSearchKeyTunnel(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var items = _box.ItemsSource?.Cast<object>().ToList();
            if (items is { Count: > 0 })
            {
                _box.SelectedItem = items[0];
            }

            _box.IsDropDownOpen = false;
            e.Handled = true;
        }
    }

    // What the search box doesn't use stays out of the combo box, which would act on arrows and space.
    private void OnSearchKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            e.Handled = true;
        }
    }
}
