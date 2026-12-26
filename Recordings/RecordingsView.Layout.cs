using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Super.Launcher;

// How the page is laid out: the toolbar on top, the list on the left, and the video or the log on the right.
internal sealed partial class RecordingsView
{
    private void BuildLayout()
    {
        foreach (var text in new[] { _summary, _meta, _treeHint, _activity })
        {
            text.Foreground = this.ThemeBrush("SecondaryTextBrush");
        }

        var toolbar = BuildToolbar();
        DockPanel.SetDock(toolbar, Dock.Top);
        var splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
        var pane = BuildPane();
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(pane, 2);
        var body = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(260, GridUnitType.Pixel) { MinWidth = 180 },
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star) { MinWidth = 320 },
            },
            Children = { BuildList(), splitter, pane },
        };
        Child = new DockPanel { Children = { toolbar, body } };
    }

    private DockPanel BuildToolbar()
    {
        ToolTip.SetTip(_recordAll, "Make every recording");
        ToolTip.SetTip(_recordSelected, "Make the picked recording, or every one under the picked kind or group");
        ToolTip.SetTip(_cancel, "Stop the script this page started, and everything it started");
        ToolTip.SetTip(_refresh, "Build the game and read the list again");
        ToolTip.SetTip(_openFolder, "Show the picked recordings' videos in the file manager, or the results folder");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var button in new[] { _recordAll, _recordSelected, _cancel, _refresh, _openFolder })
        {
            button.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(button);
        }

        var filters = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        foreach (var box in new[] { _showPassed, _showFailed, _showNotRun })
        {
            box.Margin = new Thickness(0, 0, 12, 0);
            box.VerticalAlignment = VerticalAlignment.Center;
            box.IsCheckedChanged += (_, _) => BuildTree();
            filters.Children.Add(box);
        }

        buttons.Children.Add(filters);
        buttons.Children.Add(_summary);
        return new DockPanel { Margin = new Thickness(8, 6), Children = { buttons } };
    }

    // The list, with its search on top.
    private Grid BuildList()
    {
        _search.Box.PlaceholderText = "Search recordings";
        _search.Clear.BorderThickness = new Thickness(0);
        ToolTip.SetTip(_search.Box, "Fuzzy search by id, group or kind. Ctrl+F; Esc clears; Enter picks the first match.");
        Grid.SetRow(_tree, 1);
        Grid.SetRow(_treeHint, 1);
        return new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children = { _search, _tree, _treeHint },
        };
    }

    // The video and the log are two tabs of the right pane; what is busy (the list, a recording) shows beside them, so
    // it is seen on either.
    private Grid BuildPane()
    {
        _videoTab.Classes.Add("TabButton");
        _logTab.Classes.Add("TabButton");
        _activityBox.Children.Add(new ProgressBar { IsIndeterminate = true, Width = 80, Height = 4, VerticalAlignment = VerticalAlignment.Center });
        _activityBox.Children.Add(_activity);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0), Children = { _videoTab, _logTab } };
        var what = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _title, _meta } };
        DockPanel.SetDock(_activityBox, Dock.Right);
        DockPanel.SetDock(tabs, Dock.Left);
        var strip = new Border
        {
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new DockPanel { Margin = new Thickness(4, 0, 0, 0), Children = { _activityBox, tabs, what } },
        };
        var pages = new Grid { Children = { _video, _logPanel } };
        Grid.SetRow(pages, 1);
        return new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children = { strip, pages },
        };
    }

    private void HookControls()
    {
        _recordAll.Click += (_, _) => Record([]);
        _recordSelected.Click += (_, _) => Record(_tree.PickedIds);
        _cancel.Click += (_, _) => Cancel();
        _refresh.Click += (_, _) => Reload(build: true);
        _openFolder.Click += (_, _) => OpenFolder();
        _video.OpenButton.Click += (_, _) => OpenVideo();
        _videoTab.IsCheckedChanged += (_, _) => ShowPane();
        _logTab.IsCheckedChanged += (_, _) => ShowPane();
        _search.Changed += BuildTree;
        _tree.PickChanged += ShowDetails;
        _tree.DoubleTapped += OnDoubleClick;
        _tree.AddHandler(ContextRequestedEvent, OnContextRequested, RoutingStrategies.Tunnel);
        _tree.ContextMenu = new ContextMenu();
        AddHandler(KeyDownEvent, (_, e) => OnPreviewKeyDown(e), RoutingStrategies.Tunnel);
    }
}
