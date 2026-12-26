using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;

namespace Super.Launcher;

// Shows on the launcher's taskbar button what it's doing. The window's own icon gets a badge: grey while it builds or
// starts, a green play mark while a game runs and a red cross after a build, start or game fails. It's the icon, not a
// taskbar overlay, as Windows hides overlays when "Show badges on taskbar apps" is off. On Windows a moving bar runs
// along the button while it's busy, and the button's tooltip reads the status; both are ITaskbarList3 calls. Elsewhere
// only the icon changes.
internal sealed class TaskbarStatus
{
    private const int Size = 64;

    // The launcher's panel colour, for the badge's ring and mark. The fills are its secondary text, success and error colours.
    private static readonly IBrush Ink = Theme.Frozen(Color.FromRgb(0x1E, 0x20, 0x24));

    private readonly Window _window;
    private readonly WindowIcon? _original;
    private readonly WindowIcon? _busy;
    private readonly WindowIcon? _playing;
    private readonly WindowIcon? _failed;
    private readonly TaskbarList? _list;

    public TaskbarStatus(Window window)
    {
        _window = window;
        _original = window.Icon;
        if (OperatingSystem.IsWindows())
        {
            _list = TaskbarList.Create();
        }

        if (AppIcon() is not { } icon)
        {
            return;
        }

        _busy = Badged(icon, Color.FromRgb(0xB5, 0xB8, 0xC0), "M17 32a3 3 0 1 0 0.01 0M32 32a3 3 0 1 0 0.01 0M47 32a3 3 0 1 0 0.01 0", stroke: true);
        _playing = Badged(icon, Color.FromRgb(0x7F, 0xC2, 0x8A), "M24 17L47 32L24 47Z", stroke: false);
        _failed = Badged(icon, Color.FromRgb(0xE0, 0x6C, 0x75), "M21 21L43 43M43 21L21 43", stroke: true);
    }

    public void Show(bool busy, bool playing, bool failed, string status)
    {
        if (_window.TryGetPlatformHandle() is { HandleDescriptor: "HWND" } handle)
        {
            _list?.Show(handle.Handle, busy, status);
        }

        // The window's first icon puts back the exe's own.
        _window.Icon = busy ? _busy : playing ? _playing : failed ? _failed : _original;
    }

    // The launcher's icon, or null if it can't be read.
    private static Bitmap? AppIcon()
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://Super.Launcher/app.ico"));
            return new Bitmap(stream);
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    // The icon with a disc in color in its lower right corner, marked in the panel colour: a filled shape or, with stroke, lines.
    // The mark is drawn on a 64x64 grid around the disc's centre.
    private static WindowIcon Badged(Bitmap icon, Color color, string mark, bool stroke)
    {
        const double badge = Size * 0.58;
        var bitmap = new RenderTargetBitmap(new PixelSize(Size, Size), new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
        {
            context.DrawImage(icon, new Rect(0, 0, Size, Size));
            var centre = new Point(Size - badge / 2, Size - badge / 2);
            context.DrawEllipse(new ImmutableSolidColorBrush(color), new Pen(Ink, 3), centre, badge / 2 - 1.5, badge / 2 - 1.5);
            var geometry = Geometry.Parse(mark);
            double scale = badge / Size;
            var transform = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(centre.X - 32 * scale, centre.Y - 32 * scale);
            using (context.PushTransform(transform))
            {
                if (stroke)
                {
                    context.DrawGeometry(null, new Pen(Ink, 4, lineCap: PenLineCap.Round), geometry);
                }
                else
                {
                    context.DrawGeometry(Ink, new Pen(Ink, 2, lineJoin: PenLineJoin.Round), geometry);
                }
            }
        }

        return new WindowIcon(bitmap);
    }
}
