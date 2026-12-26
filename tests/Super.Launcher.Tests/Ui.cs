using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Super.Launcher.Tests;

// Showing, finding and working controls.
internal static class Ui
{
    // The content alone in a window.
    public static Window Show(Control content, double width, double height)
    {
        var window = new Window { Content = content, Width = width, Height = height };
        window.Show();
        WindowShots.Settle();
        return window;
    }

    public static IEnumerable<T> Descendants<T>(this Visual root) => root.GetVisualDescendants().OfType<T>();

    // The first control of a kind that shows a text, such as a button or a check box.
    public static T WithText<T>(this Visual root, string text) where T : ContentControl =>
        root.Descendants<T>().First(control => control.Content as string == text);

    public static void Press(this Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    // Presses a toggle so that it ends on or off, as a click leaves it.
    public static void Press(this ToggleButton button, bool on)
    {
        button.IsChecked = on;
        button.Press();
    }

    // Lets the left mouse button go over a control: what a swatch and a curve tile open or pick on.
    public static void ReleaseLeftButton(this Control control, Window window) => control.RaiseEvent(new PointerReleasedEventArgs(
        control, new Pointer(0, PointerType.Mouse, true), window, default, 0,
        new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left)
    { RoutedEvent = InputElement.PointerReleasedEvent });

    public static Color ColorOf(IBrush? brush) => ((ISolidColorBrush)brush!).Color;
}
