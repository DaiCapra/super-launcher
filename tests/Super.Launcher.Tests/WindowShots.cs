using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

namespace Super.Launcher.Tests;

// Saves what a window looks like as a PNG, so a view can be looked at without running the app. Call it inside an
// [AvaloniaFact]. The folder is SUPER_LAUNCHER_SHOTS, or "super-launcher-shots" in the temp folder.
public static class WindowShots
{
    public static string Folder { get; set; } =
        Environment.GetEnvironmentVariable("SUPER_LAUNCHER_SHOTS") ?? Path.Combine(Path.GetTempPath(), "super-launcher-shots");

    // The modifier of the editor's shortcuts and the recordings page: Cmd on macOS, Ctrl elsewhere.
    public static RawInputModifiers CommandKey => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    // Shows the window at a normal size, so it isn't the maximized one the launcher opens as.
    public static void ShowNormal(Window window, double width = 920, double height = 640)
    {
        window.WindowState = WindowState.Normal;
        window.Width = width;
        window.Height = height;
        window.Show();
        Settle();
    }

    // Lets layout and the render timer run, so what is drawn is what was asked for.
    public static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    // Writes the window to Folder/name.png and returns the path.
    public static string Save(TopLevel window, string name)
    {
        Settle();
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, name + ".png");
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("The window drew no frame.");
        #pragma warning disable CS0618 // The overload without options is the one that writes a plain PNG.
        frame.Save(path);
#pragma warning restore CS0618
        return path;
    }

    // Moves the pointer over a control, so :pointerover styles apply, and returns where it went.
    public static Point Hover(TopLevel window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window) ?? default;
        window.MouseMove(point);
        Settle();
        return point;
    }
}
