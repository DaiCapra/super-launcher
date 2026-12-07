using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Super.Launcher;

// The Settings tab: a strip of the game's settings tabs from launcher.json, a search box, and the open tab's page.
internal sealed class SettingsView : Border
{
    private readonly List<(SettingsTabProfile Tab, RadioButton Button, ISettingsPage? Page)> _tabs = [];
    private readonly ContentControl _page = new();
    private readonly TextBox _search = new() { Width = 220, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Filter fields by name or path" };
    private SettingsFiles? _files;
    private SettingsProfile? _profile;
    private bool _loading;

    // The open tab changed.
    public event Action? TabChanged;

    public SettingsFiles? Files => _files;

    public string ActiveTab => _tabs.FirstOrDefault(tab => tab.Button.IsChecked == true).Tab?.Name ?? "";

    public void Load(string root, SettingsProfile profile, string activeTab)
    {
        _files = new SettingsFiles(root, Dispatcher);
        _profile = profile;
        Background = (Brush)FindResource("WindowBrush");
        BorderBrush = (Brush)FindResource("PanelBorderBrush");
        BorderThickness = new Thickness(0, 1, 0, 0);

        var strip = new DockPanel { Margin = new Thickness(16, 0, 16, 0) };
        var search = new StackPanel { Orientation = Orientation.Horizontal };
        search.Children.Add(new TextBlock { Text = "Search", Style = (Style)FindResource("FieldLabel") });
        search.Children.Add(_search);
        DockPanel.SetDock(search, Dock.Right);
        strip.Children.Add(search);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        strip.Children.Add(buttons);
        _search.TextChanged += (_, _) => Current?.Filter(_search.Text);

        foreach (var tab in profile.Tabs)
        {
            var button = new RadioButton { Content = tab.Name, GroupName = "SettingsTab", Style = (Style)FindResource("TabButton"), Height = 32,
                ToolTip = tab.Overrides is null ? tab.File : $"{tab.File}, overriding {tab.Overrides}" };
            button.Checked += (_, _) => Open(button);
            buttons.Children.Add(button);
            _tabs.Add((tab, button, null));
        }

        var layout = new DockPanel();
        var stripBorder = new Border { Child = strip, BorderBrush = BorderBrush, BorderThickness = new Thickness(0, 0, 0, 1),
            Background = (Brush)FindResource("PanelBrush") };
        DockPanel.SetDock(stripBorder, Dock.Top);
        layout.Children.Add(stripBorder);
        _page.Margin = new Thickness(24, 0, 16, 0);
        layout.Children.Add(_page);
        Child = layout;

        _loading = true;
        var active = _tabs.FirstOrDefault(tab => tab.Tab.Name == activeTab).Button ?? _tabs.FirstOrDefault().Button;
        if (active is not null)
        {
            active.IsChecked = true;
        }

        _loading = false;
    }

    // The view was opened: the page shows what's on disk now.
    public void Shown() => Current?.Shown();

    // Writes pending edits, as when the view is left or the launcher closes.
    public void Flush() => _files?.Flush();

    private ISettingsPage? Current => _tabs.FirstOrDefault(tab => tab.Button.IsChecked == true).Page;

    private void Open(RadioButton button)
    {
        int index = _tabs.FindIndex(tab => tab.Button == button);
        var (tab, _, page) = _tabs[index];
        if (page is null)
        {
            page = SettingsPages.Create(new SettingsPageContext(tab, _profile!, _files!, this));
            _tabs[index] = (tab, button, page);
        }

        // Edits on the tab being left are on disk before another tab reads the same file.
        _files!.Flush();
        _page.Content = page.View;
        page.Filter(_search.Text);
        if (IsVisible)
        {
            page.Shown();
        }

        if (!_loading)
        {
            TabChanged?.Invoke();
        }
    }
}
