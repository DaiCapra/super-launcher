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

        Filters = [InfoFilter, WarningsFilter, ErrorsFilter];
        var filters = new StackPanel { Orientation = Orientation.Horizontal };
        filters.Children.AddRange(Filters);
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
        Box.TextArea.TextView.VisualLinesChanged += (_, _) => KeepAtEnd();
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

    public LogFilter InfoFilter { get; } = new("InfoIcon", "Info lines");

    public LogFilter WarningsFilter { get; } = new("WarningIcon", "Warnings", "WarningBrush");

    public LogFilter ErrorsFilter { get; } = new("ErrorIcon", "Errors", "ErrorBrush");

    public IReadOnlyList<LogFilter> Filters { get; }

    public TextBlock InfoCount => InfoFilter.Count;

    public TextBlock WarningsCount => WarningsFilter.Count;

    public TextBlock ErrorsCount => ErrorsFilter.Count;

    // What the filters say the log shows. The Play tab saves them.
    public bool ShowInfo
    {
        get => InfoFilter.IsOn;
        set => InfoFilter.IsOn = value;
    }

    public bool ShowWarnings
    {
        get => WarningsFilter.IsOn;
        set => WarningsFilter.IsOn = value;
    }

    public bool ShowErrors
    {
        get => ErrorsFilter.IsOn;
        set => ErrorsFilter.IsOn = value;
    }

    public TextEditor Box { get; }

    public LauncherLog Log { get; }

    // The filter a line of that kind counts under. All but warnings and errors are info.
    internal LogFilter FilterFor(LogKind kind) => kind switch
    {
        LogKind.Warning => WarningsFilter,
        LogKind.Error => ErrorsFilter,
        _ => InfoFilter,
    };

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
}
