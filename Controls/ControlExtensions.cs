using Avalonia.Controls;
using Avalonia.Input;

namespace Super.Launcher;

internal static class ControlExtensions
{
    // Makes a control that isn't a button work as one: a hand pointer, and clicked on a left click.
    public static void WhenClicked(this Control control, Action clicked)
    {
        control.Cursor = new Cursor(StandardCursorType.Hand);
        control.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left)
            {
                clicked();
            }
        };
    }
}
