using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Super.Launcher;

// The borderless window's own title bar: its empty part moves the window, a double click on it maximizes, and the
// caption buttons minimize, maximize or restore, and close.
public static class WindowCaption
{
    public static void Install(Window window, Control titleBar, Button minimize, Button maximize, Button close)
    {
        titleBar.PointerPressed += (_, e) => Drag(window, titleBar, e);
        minimize.Click += (_, _) => window.WindowState = WindowState.Minimized;
        maximize.Click += (_, _) => ToggleMaximize(window);
        close.Click += (_, _) => window.Close();
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property != Window.WindowStateProperty)
            {
                return;
            }

            bool maximized = window.WindowState == WindowState.Maximized;
            maximize.Content = window.FindResource(maximized ? "RestoreIcon" : "MaximizeIcon");
            string action = maximized ? "Restore" : "Maximize";
            ToolTip.SetTip(maximize, action);
            AutomationProperties.SetName(maximize, action);
        };
    }

    private static void Drag(Window window, Control titleBar, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(titleBar).Properties.IsLeftButtonPressed || e.Handled || IsInteractive(e.Source, titleBar))
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximize(window);
            return;
        }

        // The system restores a maximized window under the cursor, as its own title bar does.
        window.BeginMoveDrag(e);
    }

    // A click on a button, a tab or the start box belongs to it, not to the title bar.
    private static bool IsInteractive(object? source, Control titleBar)
    {
        for (var visual = source as Visual; visual is not null && visual != titleBar; visual = visual.GetVisualParent())
        {
            if (visual is Button or RadioButton or ComboBox or TextBox or ToggleButton)
            {
                return true;
            }
        }

        return false;
    }

    private static void ToggleMaximize(Window window) =>
        window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
