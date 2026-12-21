using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Super.Launcher;

// A busy indicator in the style of a pixel step bar: a row of square cells with a lit cell and a fading trail
// sweeping along it. Drawn from rectangles, Texel DIPs a pixel, so it stays crisp. Runs only while shown.
public sealed class StepSpinner : Border
{
    private const int Cells = 6;
    private const double Texel = 3;
    private const double CellSize = 8 * Texel;
    private const double Gap = 2 * Texel;
    private static readonly IBrush CellEdge = Super.Launcher.Theme.Frozen(Color.FromRgb(0x18, 0x18, 0x1B));
    private static readonly IBrush CellInside = Super.Launcher.Theme.Frozen(Color.FromRgb(0x22, 0x26, 0x2F));
    private static readonly IBrush FillTop = Super.Launcher.Theme.Frozen(Color.FromRgb(0x88, 0x83, 0xAD));
    private static readonly IBrush FillBottom = Super.Launcher.Theme.Frozen(Color.FromRgb(0x6A, 0x66, 0x87));
    private static readonly double[] Trail = [1, 0.55, 0.25];

    private readonly Control[] _fills = new Control[Cells];
    private readonly DispatcherTimer _timer;
    private readonly VisibleWatch _watch;
    private int _head;

    public StepSpinner()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        UseLayoutRounding = true;

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < Cells; i++)
        {
            row.Children.Add(Cell(i));
        }
        Child = row;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(110), DispatcherPriority.Render, (_, _) => Step());
        _timer.Stop();
        // Effective visibility: the spinner may be shown by itself but sit in a hidden tab, or out of the window.
        _watch = new VisibleWatch(this, Sync);
    }

    private void Sync(bool visible)
    {
        if (visible)
        {
            _head = 0;
            Step();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    // Whether the sweep is running, for tests.
    internal bool Running => _timer.IsEnabled;

    // The opacity of each cell's fill, for tests.
    internal IReadOnlyList<double> Opacities => _fills.Select(fill => fill.Opacity).ToList();

    private Control Cell(int index)
    {
        var fill = new Grid { Width = 6 * Texel, Height = 6 * Texel, Opacity = 0, RowDefinitions = new RowDefinitions("4*,2*") };
        var bottom = new Border { Background = FillBottom };
        Grid.SetRow(bottom, 1);
        fill.Children.Add(new Border { Background = FillTop });
        fill.Children.Add(bottom);
        _fills[index] = fill;

        return new Border
        {
            Width = CellSize,
            Height = CellSize,
            Margin = new Thickness(index == 0 ? 0 : Gap, 0, 0, 0),
            Background = CellInside,
            BorderBrush = CellEdge,
            BorderThickness = new Thickness(Texel),
            Child = fill,
        };
    }

    private void Step()
    {
        for (int i = 0; i < Cells; i++)
        {
            int behind = (_head - i + Cells) % Cells;
            _fills[i].Opacity = behind < Trail.Length ? Trail[behind] : 0;
        }
        _head = (_head + 1) % Cells;
    }
}
