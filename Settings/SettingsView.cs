using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Super.Launcher;

// The Settings tab: a strip of the game's settings tabs from launcher.json, a search box, and the open tab's page.
internal sealed class SettingsView : Border
{
    private readonly List<Tab> _tabs = [];
    private readonly ContentControl _page = new();
    private readonly SearchBox _search = new("Search settings") { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 2), Box = { Width = 220 } };
    private SettingsProfile? _profile;
    private bool _loading;

    public SettingsView()
    {
        ToolTip.SetTip(_search.Box, "Filter fields by name or path");
        _search.Changed += () => Page?.Filter(_search.Text);
    }

    // The open tab changed.
    public event Action? TabChanged;

    public SettingsFiles? Files { get; private set; }

    public string ActiveTab => OpenTab?.Profile.Name ?? "";

    // The open tab's page, once it has been made.
    internal ISettingsPage? Page => OpenTab?.Page;

    internal TextBox Search => _search.Box;

    private Tab? OpenTab => _tabs.FirstOrDefault(tab => tab.Button.IsChecked == true);

    public void Load(string root, SettingsProfile profile, string activeTab)
    {
        Files = new SettingsFiles(root);
        _profile = profile;
        Background = this.ThemeBrush("WindowBrush");
        BorderBrush = this.ThemeBrush("PanelBorderBrush");
        BorderThickness = new Thickness(0, 1, 0, 0);

        var strip = new DockPanel { Margin = new Thickness(16, 0, 16, 0) };
        var search = new StackPanel { Orientation = Orientation.Horizontal };
        var label = new TextBlock { Text = "Search" };
        label.ThemeClass("FieldLabel");
        search.Children.Add(label);
        search.Children.Add(_search);
        DockPanel.SetDock(search, Dock.Right);
        strip.Children.Add(search);
        var buttons = new WrapPanel();
        strip.Children.Add(buttons);

        foreach (var tabProfile in profile.Tabs)
        {
            var button = new RadioButton { Content = tabProfile.Name, GroupName = "SettingsTab", Height = 32 };
            button.ThemeClass("TabButton");
            ToolTip.SetTip(button, tabProfile.Overrides is null ? string.Join(", ", tabProfile.AllFiles) : $"{tabProfile.File}, overriding {tabProfile.Overrides}");
            var tab = new Tab(tabProfile, button);
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked == true)
                {
                    Open(tab);
                }
            };
            buttons.Children.Add(button);
            _tabs.Add(tab);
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
        if ((_tabs.FirstOrDefault(tab => tab.Profile.Name == activeTab) ?? _tabs.FirstOrDefault()) is { } active)
        {
            active.Button.IsChecked = true;
        }

        _loading = false;
    }

    // The view was opened: the page shows what's on disk now.
    public void Shown() => Page?.Shown();

    // Writes pending edits, as when the view is left or the launcher closes.
    public void Flush()
    {
        Files?.Flush();
        foreach (var tab in _tabs)
        {
            tab.Page?.Flush();
        }
    }

    private void Open(Tab tab)
    {
        var page = tab.Page ??= SettingsPages.Create(new SettingsPageContext(tab.Profile, _profile!, Files!, this));

        // Edits on the tab being left are on disk before another tab reads the same file.
        Flush();
        _page.Content = page.View;
        page.Filter(_search.Text);
        if (IsEffectivelyVisible)
        {
            page.Shown();
        }

        if (!_loading)
        {
            TabChanged?.Invoke();
        }
    }

    // A tab, and its page once it has been opened.
    private sealed class Tab(SettingsTabProfile profile, RadioButton button)
    {
        public SettingsTabProfile Profile { get; } = profile;
        public RadioButton Button { get; } = button;
        public ISettingsPage? Page { get; set; }
    }
}
