using System.Runtime.InteropServices;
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

    // ITaskbarList3, called through its function table: the project turns built-in COM off, so a COM interface type
    // can't be used, and plain delegates over the table's slots need no unsafe code.
    private sealed class TaskbarList
    {
        private const int HrInitSlot = 3;
        private const int SetProgressStateSlot = 10;
        private const int SetThumbnailTooltipSlot = 19;
        private const int ProgressNone = 0;
        private const int ProgressIndeterminate = 1;
        private static readonly Guid TaskbarListClass = new("56FDF344-FD6D-11d0-958A-006097C9A090");
        private static readonly Guid TaskbarList3Interface = new("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF");

        private readonly SetProgressStateCall _setProgressState;
        private readonly SetThumbnailTooltipCall _setTooltip;
        private readonly IntPtr _self;

        private TaskbarList(IntPtr self)
        {
            _self = self;
            _setProgressState = Slot<SetProgressStateCall>(self, SetProgressStateSlot);
            _setTooltip = Slot<SetThumbnailTooltipCall>(self, SetThumbnailTooltipSlot);
        }

        // Null when Windows has no taskbar list to give, as in a service session.
        public static TaskbarList? Create()
        {
            try
            {
                var clsid = TaskbarListClass;
                var iid = TaskbarList3Interface;
                if (CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out var self) < 0 || self == IntPtr.Zero)
                {
                    return null;
                }

                return Slot<HrInitCall>(self, HrInitSlot)(self) < 0 ? null : new TaskbarList(self);
            }
            catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException or ArgumentException)
            {
                return null;
            }
        }

        public void Show(IntPtr window, bool busy, string status)
        {
            _setProgressState(_self, window, busy ? ProgressIndeterminate : ProgressNone);
            _setTooltip(_self, window, status);
        }

        // The function in slot of the object's table: the object's first field points to the table.
        private static T Slot<T>(IntPtr self, int slot) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(self), slot * IntPtr.Size));

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int HrInitCall(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SetProgressStateCall(IntPtr self, IntPtr window, int state);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        private delegate int SetThumbnailTooltipCall(IntPtr self, IntPtr window, [MarshalAs(UnmanagedType.LPWStr)] string tip);

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr result);
    }
}
