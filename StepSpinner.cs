using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Super.Launcher;

// A busy indicator in the style of a pixel step bar: a row of square cells with a lit cell and a fading trail
// sweeping along it. Drawn from rectangles, Texel DIPs a pixel, so it stays crisp. Runs only while shown.
public sealed class StepSpinner : Border
{
    private const int Cells = 6;
    private const double Texel = 3;
    private const double CellSize = 8 * Texel;
    private const double Gap = 2 * Texel;
    private static readonly Brush CellEdge = Frozen(0x18, 0x18, 0x1B);
    private static readonly Brush CellInside = Frozen(0x22, 0x26, 0x2F);
    private static readonly Brush FillTop = Frozen(0x88, 0x83, 0xAD);
    private static readonly Brush FillBottom = Frozen(0x6A, 0x66, 0x87);
    private static readonly double[] Trail = [1, 0.55, 0.25];

    private readonly UIElement[] _fills = new UIElement[Cells];
    private readonly DispatcherTimer _timer;
    private int _head;

    public StepSpinner()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        SnapsToDevicePixels = true;

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < Cells; i++)
        {
            row.Children.Add(Cell(i));
        }
        Child = row;

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(110), DispatcherPriority.Render, (_, _) => Step(), Dispatcher);
        _timer.Stop();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _head = 0;
                Step();
                _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
        };
    }

    private UIElement Cell(int index)
    {
        var fill = new Grid { Width = 6 * Texel, Height = 6 * Texel, Opacity = 0 };
        fill.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4, GridUnitType.Star) });
        fill.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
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

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
