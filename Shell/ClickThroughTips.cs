using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Win32;
using static Super.Launcher.Native;

namespace Super.Launcher;

// Lets the mouse through tooltips. A tooltip is a window of its own, and near an edge of the screen it can open under
// the pointer, where it would take the click meant for the button below it.
// Windows only: elsewhere a tooltip still takes the mouse.
public static class ClickThroughTips
{
    // Once, for every tooltip the app shows.
    public static void Install()
    {
        if (OperatingSystem.IsWindows())
        {
            Control.LoadedEvent.AddClassHandler<ToolTip>(OnTipLoaded);
        }
    }

    // Each time a tooltip opens it gets a new window.
    private static void OnTipLoaded(ToolTip tip, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(tip) is { } popup and not Window)
        {
            Win32Properties.AddWndProcHookCallback(popup, Hook);
        }
    }

    // Transparent sends the mouse on to the window below, the launcher's.
    private static IntPtr Hook(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmNcHitTest)
        {
            return IntPtr.Zero;
        }

        handled = true;
        return HtTransparent;
    }
}
