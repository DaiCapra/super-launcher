using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Super.Launcher;

// The borderless window's own title bar: its empty part moves the window, a double click on it maximizes, and the
// caption buttons minimize, maximize or restore, and close.
public static class WindowCaption
{
    public static void Install(Window window, UIElement titleBar, Button minimize, Button maximize, Button close)
    {
        titleBar.MouseLeftButtonDown += (_, e) => Drag(window, e);
        minimize.Click += (_, _) => window.WindowState = WindowState.Minimized;
        maximize.Click += (_, _) => ToggleMaximize(window);
        close.Click += (_, _) => window.Close();
        window.StateChanged += (_, _) =>
        {
            bool maximized = window.WindowState == WindowState.Maximized;
            maximize.Content = maximized ? "\uE923" : "\uE922";
            string action = maximized ? "Restore" : "Maximize";
            maximize.ToolTip = action;
            AutomationProperties.SetName(maximize, action);
        };
    }

    private static void Drag(Window window, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximize(window);
            return;
        }

        if (window.WindowState == WindowState.Maximized)
        {
            RestoreUnderCursor(window, e);
        }

        window.DragMove();
    }

    // Restores a maximized window so it sits under the cursor, as the native title bar does.
    private static void RestoreUnderCursor(Window window, MouseButtonEventArgs e)
    {
        var position = e.GetPosition(window);
        double ratio = position.X / window.ActualWidth;
        var screen = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformFromDevice.Transform(window.PointToScreen(position))
            ?? window.PointToScreen(position);
        window.WindowState = WindowState.Normal;
        window.Left = screen.X - window.RestoreBounds.Width * ratio;
        window.Top = screen.Y - 16;
    }

    private static void ToggleMaximize(Window window) =>
        window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
