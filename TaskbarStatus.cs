using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace Super.Launcher;

// Shows on the launcher's taskbar button what it's doing. The window's own icon gets a badge: grey while it builds or
// starts, a green play mark while a game runs and a red cross after a build, start or game fails. It's the icon, not a
// taskbar overlay, as Windows hides overlays when "Show badges on taskbar apps" is off. A moving bar runs along the
// button while it's busy, and the button's tooltip reads the status.
internal sealed class TaskbarStatus
{
    private const int Size = 64;

    // The launcher's panel colour, for the badge's ring and mark. The fills are its secondary text, success and error colours.
    private static readonly Brush Ink = Theme.Frozen(Color.FromRgb(0x1E, 0x20, 0x24));

    private readonly Window _window;
    private readonly TaskbarItemInfo _info = new();
    private readonly ImageSource? _busy;
    private readonly ImageSource? _playing;
    private readonly ImageSource? _failed;

    public TaskbarStatus(Window window)
    {
        _window = window;
        window.TaskbarItemInfo = _info;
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
        _info.ProgressState = busy ? TaskbarItemProgressState.Indeterminate : TaskbarItemProgressState.None;
        _info.Description = status;
        // Null puts back the exe's icon.
        _window.Icon = busy ? _busy : playing ? _playing : failed ? _failed : null;
    }

    // The largest image in the launcher's icon, or null if it can't be read.
    private static BitmapSource? AppIcon()
    {
        try
        {
            var decoder = new IconBitmapDecoder(new Uri("pack://application:,,,/app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            return decoder.Frames.MaxBy(frame => frame.PixelWidth);
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    // The icon with a disc in color in its lower right corner, marked in the panel colour: a filled shape or, with stroke, lines.
    // The mark is drawn on a 64x64 grid around the disc's centre.
    private static ImageSource Badged(BitmapSource icon, Color color, string mark, bool stroke)
    {
        const double badge = Size * 0.58;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(icon, new Rect(0, 0, Size, Size));
            var centre = new Point(Size - badge / 2, Size - badge / 2);
            context.DrawEllipse(new SolidColorBrush(color), new Pen(Ink, 3), centre, badge / 2 - 1.5, badge / 2 - 1.5);
            var geometry = Geometry.Parse(mark).Clone();
            double scale = badge / Size;
            var transform = new TransformGroup();
            transform.Children.Add(new ScaleTransform(scale, scale));
            transform.Children.Add(new TranslateTransform(centre.X - 32 * scale, centre.Y - 32 * scale));
            geometry.Transform = transform;
            if (stroke)
            {
                context.DrawGeometry(null, new Pen(Ink, 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geometry);
            }
            else
            {
                context.DrawGeometry(Ink, new Pen(Ink, 2) { LineJoin = PenLineJoin.Round }, geometry);
            }
        }

        var bitmap = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
