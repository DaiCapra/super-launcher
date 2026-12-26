using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Super.Launcher;

// A switch above the log that shows or hides one sort of line: an icon, and beside it how many such lines the log
// holds, shown or not.
internal sealed class LogFilter : ToggleButton
{
    // brush colours the icon, which otherwise follows the button's text.
    public LogFilter(string icon, string tip, string? brush = null)
    {
        Classes.Add("LogFilterButton");
        ToolTip.SetTip(this, tip);
        AutomationProperties.SetName(this, tip);

        var path = new Path
        {
            Width = 24, Height = 24, StrokeThickness = 2, StrokeJoin = PenLineJoin.Round, StrokeLineCap = PenLineCap.Round,
        };
        path.Bind(Path.DataProperty, path.GetResourceObservable(icon));
        path.Bind(Shape.StrokeProperty, brush is null ? this.GetObservable(ForegroundProperty) : path.GetResourceObservable(brush));
        Count.Bind(TextBlock.ForegroundProperty, this.GetObservable(ForegroundProperty));
        Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { new Viewbox { Width = 14, Height = 14, Margin = new Thickness(0, 0, 6, 0), Child = path }, Count },
        };
    }

    // How many of the log's lines are of this sort. ShowLines puts it on the button.
    public int Lines { get; set; }

    public TextBlock Count { get; } = new() { Text = "0", VerticalAlignment = VerticalAlignment.Center };

    public bool IsOn
    {
        get => IsChecked == true;
        set => IsChecked = value;
    }

    // Styled as the ToggleButton it is.
    protected override Type StyleKeyOverride => typeof(ToggleButton);

    public void ShowLines() => Count.Text = Lines.ToString();
}
