using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Super.Launcher;

// Thin strips along the window's edges that start a resize. Windows does this itself for a borderless window with a
// resize border; macOS and Linux don't, so the launcher draws its own there.
public static class ResizeGrips
{
    private const double Thickness = 5;

    public static void Install(Window window, Grid root)
    {
        var edges = new (WindowEdge Edge, HorizontalAlignment Horizontal, VerticalAlignment Vertical, StandardCursorType Cursor)[]
        {
            (WindowEdge.North, HorizontalAlignment.Stretch, VerticalAlignment.Top, StandardCursorType.TopSide),
            (WindowEdge.South, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, StandardCursorType.BottomSide),
            (WindowEdge.West, HorizontalAlignment.Left, VerticalAlignment.Stretch, StandardCursorType.LeftSide),
            (WindowEdge.East, HorizontalAlignment.Right, VerticalAlignment.Stretch, StandardCursorType.RightSide),
            (WindowEdge.NorthWest, HorizontalAlignment.Left, VerticalAlignment.Top, StandardCursorType.TopLeftCorner),
            (WindowEdge.NorthEast, HorizontalAlignment.Right, VerticalAlignment.Top, StandardCursorType.TopRightCorner),
            (WindowEdge.SouthWest, HorizontalAlignment.Left, VerticalAlignment.Bottom, StandardCursorType.BottomLeftCorner),
            (WindowEdge.SouthEast, HorizontalAlignment.Right, VerticalAlignment.Bottom, StandardCursorType.BottomRightCorner),
        };

        foreach (var (edge, horizontal, vertical, cursor) in edges)
        {
            bool corner = horizontal != HorizontalAlignment.Stretch && vertical != VerticalAlignment.Stretch;
            var grip = new Border
            {
                Background = Brushes.Transparent,
                HorizontalAlignment = horizontal,
                VerticalAlignment = vertical,
                Width = horizontal == HorizontalAlignment.Stretch ? double.NaN : corner ? Thickness * 2 : Thickness,
                Height = vertical == VerticalAlignment.Stretch ? double.NaN : corner ? Thickness * 2 : Thickness,
                Cursor = new Cursor(cursor),
                [Grid.RowSpanProperty] = root.RowDefinitions.Count,
            };
            var captured = edge;
            grip.PointerPressed += (_, e) =>
            {
                if (window.WindowState == WindowState.Normal && window.CanResize && e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
                {
                    window.BeginResizeDrag(captured, e);
                }
            };
            root.Children.Add(grip);
        }
    }
}
