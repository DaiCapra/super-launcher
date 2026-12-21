using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.VisualTree;
using AvaloniaEdit;

namespace Super.Launcher;

// A log like the Play tab's, built in code for a view that has none of its own: the filter buttons for info, warnings and
// errors with their counts above a read-only text editor, driven by a LauncherLog.
internal sealed class LogPanel : Grid
{
    private bool _scrollToEnd;

    public LogPanel()
    {
        RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        RowDefinitions.Add(new RowDefinition(GridLength.Star));

        InfoFilter = Filter("InfoIcon", "Info lines", null, out var infoCount);
        WarningsFilter = Filter("WarningIcon", "Warnings", "WarningBrush", out var warningsCount);
        ErrorsFilter = Filter("ErrorIcon", "Errors", "ErrorBrush", out var errorsCount);
        InfoCount = infoCount;
        WarningsCount = warningsCount;
        ErrorsCount = errorsCount;
        var filters = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var filter in new[] { InfoFilter, WarningsFilter, ErrorsFilter })
        {
            filters.Children.Add(filter);
        }

        var bar = new Border { Child = filters, Padding = new Thickness(10, 8) };
        bar.Bind(Border.BorderBrushProperty, bar.GetResourceObservable("PanelBorderBrush"));
        bar.BorderThickness = new Thickness(0, 1, 0, 0);
        Children.Add(bar);

        // The editor's own styles: without them it has no template and draws nothing.
        Styles.Add(new StyleInclude(new Uri("avares://AvaloniaEdit/")) { Source = new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml") });

        Box = new TextEditor
        {
            IsReadOnly = true,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(10, 8),
            FontSize = 12,
            FontWeight = Super.Launcher.Theme.MonoWeight,
            WordWrap = true,
            ShowLineNumbers = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Box.Bind(TemplatedControl.BackgroundProperty, Box.GetResourceObservable("PanelBrush"));
        Box.Bind(TemplatedControl.ForegroundProperty, Box.GetResourceObservable("TextBrush"));
        Box.Bind(TemplatedControl.BorderBrushProperty, Box.GetResourceObservable("PanelBorderBrush"));
        Box.Bind(TemplatedControl.FontFamilyProperty, Box.GetResourceObservable("MonoFont"));
        Box.TextArea.Bind(AvaloniaEdit.Editing.TextArea.SelectionBrushProperty, Box.GetResourceObservable("AccentBrush"));
        Box.TextArea.SelectionCornerRadius = 0;
        Box.TextArea.SelectionBorder = null;
        // A read-only log has no caret to show, and nothing to edit by dragging.
        Box.TextArea.Caret.CaretBrush = Brushes.Transparent;
        // The editor lets the last line scroll up to the top by default; the log ends at its last line, as WPF's does.
        Box.Options.AllowScrollBelowDocument = false;
        Box.TextArea.Options.EnableTextDragDrop = false;
        Box.TextArea.Options.HighlightCurrentLine = false;
        Box.TextArea.Options.EnableHyperlinks = false;
        Box.TextArea.Options.EnableEmailHyperlinks = false;
        Box.TextArea.TextView.VisualLinesChanged += OnLinesLaidOut;
        Box.AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) => KeepAtEnd());
        Box.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (e.Delta.Y > 0)
            {
                StopFollowing();
            }
        }, RoutingStrategies.Tunnel);
        Box.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.Source is Visual source && source.FindAncestorOfType<ScrollBar>(includeSelf: true) is not null)
            {
                StopFollowing();
            }
        }, RoutingStrategies.Tunnel);
        Box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.PageUp or Key.Up or Key.Home)
            {
                StopFollowing();
            }
        }, RoutingStrategies.Tunnel);
        SetRow(Box, 1);
        Children.Add(Box);
        Log = new LauncherLog(this);
    }

    public ToggleButton InfoFilter { get; }

    public ToggleButton WarningsFilter { get; }

    public ToggleButton ErrorsFilter { get; }

    public TextBlock InfoCount { get; }

    public TextBlock WarningsCount { get; }

    public TextBlock ErrorsCount { get; }

    // What the filters say the log shows. The Play tab saves them.
    public bool ShowInfo
    {
        get => InfoFilter.IsChecked == true;
        set => InfoFilter.IsChecked = value;
    }

    public bool ShowWarnings
    {
        get => WarningsFilter.IsChecked == true;
        set => WarningsFilter.IsChecked = value;
    }

    public bool ShowErrors
    {
        get => ErrorsFilter.IsChecked == true;
        set => ErrorsFilter.IsChecked = value;
    }

    public TextEditor Box { get; }

    public LauncherLog Log { get; }

    internal double VerticalOffset => Box.VerticalOffset;

    // Whether the view shows the last line, give or take a few pixels, or is on its way there after new lines.
    internal bool IsAtEnd() => _scrollToEnd || ShowsEnd();

    // The editor scrolls to the end by whole lines, so the last one may stay a few pixels short: a line's slack.
    private bool ShowsEnd() =>
        Box.VerticalOffset + Box.ViewportHeight >= Box.ExtentHeight - 4 - Box.TextArea.TextView.DefaultLineHeight;

    // The extent only grows when the editor lays out its new lines, which is after this call, so the scroll is asked for
    // again each time the lines are laid out until the end is in view.
    internal void ScrollToEnd()
    {
        _scrollToEnd = true;
        Box.ScrollToEnd();
    }

    // Following the end goes on until the user scrolls away: the extent keeps changing as lines are measured (and as old
    // ones are trimmed), so one scroll to the end is not enough, and the view is put back whenever the extent moves.
    private void OnLinesLaidOut(object? sender, EventArgs e) => KeepAtEnd();

    private void KeepAtEnd()
    {
        if (_scrollToEnd && Box.ExtentHeight - (Box.VerticalOffset + Box.ViewportHeight) >= 1)
        {
            Box.ScrollToEnd();
        }
    }

    // The user took the view: the wheel, the keys or the scroll bar. Following stops until they are back at the end,
    // which the next flush sees.
    private void StopFollowing() => _scrollToEnd = false;

    internal void ScrollToOffset(double offset)
    {
        _scrollToEnd = false;
        if (Box.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is { } scroller)
        {
            scroller.Offset = new Vector(0, offset);
        }
    }

    private ToggleButton Filter(string icon, string tip, string? brush, out TextBlock count)
    {
        var button = new ToggleButton();
        button.Classes.Add("LogFilterButton");
        ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, tip);
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 24, Height = 24, StrokeThickness = 2, StrokeJoin = PenLineJoin.Round, StrokeLineCap = PenLineCap.Round,
        };
        path.Bind(Avalonia.Controls.Shapes.Path.DataProperty, path.GetResourceObservable(icon));
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty,
            brush is null ? button.GetObservable(TemplatedControl.ForegroundProperty) : path.GetResourceObservable(brush));

        count = new TextBlock { Text = "0", VerticalAlignment = VerticalAlignment.Center };
        count.Bind(TextBlock.ForegroundProperty, button.GetObservable(TemplatedControl.ForegroundProperty));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new Viewbox { Width = 14, Height = 14, Margin = new Thickness(0, 0, 6, 0), Child = path });
        row.Children.Add(count);
        button.Content = row;
        return button;
    }
}
