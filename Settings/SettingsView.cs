using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Super.Launcher;

// The Settings tab: a strip of the game's settings tabs from launcher.json, a search box, and the open tab's page.
internal sealed class SettingsView : Border
{
    private readonly List<(SettingsTabProfile Tab, RadioButton Button, ISettingsPage? Page)> _tabs = [];
    private readonly ContentControl _page = new();
    private readonly TextBox _search = new() { Width = 220, VerticalAlignment = VerticalAlignment.Center };
    private SettingsFiles? _files;
    private SettingsProfile? _profile;
    private bool _loading;

    public SettingsView()
    {
        ToolTip.SetTip(_search, "Filter fields by name or path");
    }

    // The open tab changed.
    public event Action? TabChanged;

    public SettingsFiles? Files => _files;

    public string ActiveTab => OpenTab.Tab?.Name ?? "";

    // The open tab's page, once it has been made.
    internal ISettingsPage? Page => Current;

    internal TextBox Search => _search;

    public void Load(string root, SettingsProfile profile, string activeTab)
    {
        _files = new SettingsFiles(root);
        _profile = profile;
        Background = this.ThemeBrush("WindowBrush");
        BorderBrush = this.ThemeBrush("PanelBorderBrush");
        BorderThickness = new Thickness(0, 1, 0, 0);

        var strip = new DockPanel { Margin = new Thickness(16, 0, 16, 0) };
        var search = new StackPanel { Orientation = Orientation.Horizontal };
        var label = new TextBlock { Text = "Search" };
        label.ThemeClass("FieldLabel");
        search.Children.Add(label);
        search.Children.Add(BuildSearch());
        DockPanel.SetDock(search, Dock.Right);
        strip.Children.Add(search);
        var buttons = new WrapPanel();
        strip.Children.Add(buttons);

        foreach (var tab in profile.Tabs)
        {
            var button = new RadioButton { Content = tab.Name, GroupName = "SettingsTab", Height = 32 };
            button.ThemeClass("TabButton");
            ToolTip.SetTip(button, tab.Overrides is null ? string.Join(", ", tab.AllFiles) : $"{tab.File}, overriding {tab.Overrides}");
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked == true)
                {
                    Open(button);
                }
            };
            buttons.Children.Add(button);
            _tabs.Add((tab, button, null));
        }

        var layout = new DockPanel();
        var stripBorder = new Border { Child = strip, BorderBrush = BorderBrush, BorderThickness = new Thickness(0, 0, 0, 1),
            Background = this.ThemeBrush("PanelBrush") };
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

    private Grid BuildSearch()
    {
        _search.Padding = new Thickness(6, 5, 31, 5);
        AutomationProperties.SetName(_search, "Search settings");
        var clear = new Button
        {
            Content = "×",
            Width = 24,
            Height = 24,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 2, 0),
            IsVisible = false,
        };
        ToolTip.SetTip(clear, "Clear search");
        AutomationProperties.SetName(clear, "Clear search");
        clear.Click += (_, _) =>
        {
            _search.Focus();
            _search.Clear();
        };
        _search.WhenTextChanges(() =>
        {
            string text = _search.Text ?? "";
            clear.IsVisible = text.Length != 0;
            Current?.Filter(text);
        });
        return new Grid
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 2),
            Children = { _search, clear },
        };
    }

    // The view was opened: the page shows what's on disk now.
    public void Shown() => Current?.Shown();

    // Writes pending edits, as when the view is left or the launcher closes.
    public void Flush()
    {
        _files?.Flush();
        foreach (var (_, _, page) in _tabs)
        {
            page?.Flush();
        }
    }

    private (SettingsTabProfile Tab, RadioButton Button, ISettingsPage? Page) OpenTab => _tabs.FirstOrDefault(tab => tab.Button.IsChecked == true);

    private ISettingsPage? Current => OpenTab.Page;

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
        Flush();
        _page.Content = page.View;
        page.Filter(_search.Text ?? "");
        if (IsEffectivelyVisible)
        {
            page.Shown();
        }

        if (!_loading)
        {
            TabChanged?.Invoke();
        }
    }
}
