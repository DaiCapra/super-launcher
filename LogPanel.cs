using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Super.Launcher;

// A log like the Play tab's, built in code for a view that has none of its own: the filter buttons for info, warnings and
// errors with their counts above a read-only rich text box, driven by a LauncherLog.
internal sealed class LogPanel : Grid
{
    public LogPanel()
    {
        var info = Filter("InfoIcon", "Info lines", null, out var infoCount);
        var warnings = Filter("WarningIcon", "Warnings", "WarningBrush", out var warningsCount);
        var errors = Filter("ErrorIcon", "Errors", "ErrorBrush", out var errorsCount);
        var filters = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var filter in new[] { info, warnings, errors })
        {
            filters.Children.Add(filter);
        }

        var bar = new Border { Child = filters, Padding = new Thickness(10, 8, 10, 8) };
        Children.Add(bar);

        Box = new RichTextBox
        {
            IsReadOnly = true,
            IsReadOnlyCaretVisible = false,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(4, 8, 4, 8),
            FontSize = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Document = new System.Windows.Documents.FlowDocument { PagePadding = new Thickness(6, 0, 6, 0) },
        };
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        SetRow(Box, 1);
        Children.Add(Box);

        Loaded += (_, _) =>
        {
            Box.Background = this.ThemeBrush("PanelBrush");
            Box.Foreground = this.ThemeBrush("TextBrush");
            Box.BorderBrush = this.ThemeBrush("PanelBorderBrush");
            Box.SelectionBrush = this.ThemeBrush("AccentBrush");
            Box.FontFamily = (FontFamily)FindResource("MonoFont");
        };
        Log = new LauncherLog(Box, (info, infoCount), (warnings, warningsCount), (errors, errorsCount), toConsole: false);
    }

    public RichTextBox Box { get; }

    public LauncherLog Log { get; }

    private ToggleButton Filter(string icon, string tip, string? brush, out TextBlock count)
    {
        var button = new ToggleButton { Style = this.ThemeStyle("LogFilterButton"), ToolTip = tip };
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        var path = new System.Windows.Shapes.Path
        {
            Width = 24, Height = 24, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        };
        path.SetResourceReference(System.Windows.Shapes.Path.DataProperty, icon);
        if (brush is null)
        {
            path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = button });
        }
        else
        {
            path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, brush);
        }

        count = new TextBlock { Text = "0", VerticalAlignment = VerticalAlignment.Center };
        count.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = button });
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new Viewbox { Width = 14, Height = 14, Margin = new Thickness(0, 0, 6, 0), Child = path });
        row.Children.Add(count);
        button.Content = row;
        return button;
    }
}
