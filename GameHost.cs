using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Super.Launcher;

// The Game tab's window for a game to open inside: its handle goes to the game as --parent-window, and the game's
// window, a child of it, is kept the size of the host.
public sealed class GameHost : HwndHost
{
    private const int GwlStyle = -16;
    private const long WsChild = 0x40000000;
    private const long WsVisible = 0x10000000;
    private const long WsClipChildren = 0x02000000;
    private const uint GwChild = 5;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpAsyncWindowPos = 0x4000;

    // A window class painted near black, so the host doesn't flash the system's light grey while no game is in it.
    private static string? _containerClass;

    private IntPtr _container;

    // The handle to give the game, or zero until the host is on screen.
    public IntPtr Container => _container;

    // Whether FocusGame gives the game the keyboard.
    public bool TakesFocus { get; set; } = true;

    // A game hides its window when it starts closing, before it has shut down, so a hidden one counts as gone.
    public bool HasGame => Game is var game && game != IntPtr.Zero && (GetWindowLongPtr(game, GwlStyle).ToInt64() & WsVisible) != 0;

    private IntPtr Game => _container == IntPtr.Zero ? IntPtr.Zero : GetWindow(_container, GwChild);

    // Gives the keyboard to the game, as clicking it would.
    public void FocusGame()
    {
        if (HasGame && TakesFocus)
        {
            SetFocus(Game);
        }
    }

    // Async: the game handles its resize (and rebuilds its swapchain) on its own thread, so the launcher doesn't wait
    // for it, which froze the launcher while maximizing.
    public void Fit()
    {
        if (Game is var game && game != IntPtr.Zero && GetClientRect(_container, out var rect))
        {
            SetWindowPos(game, IntPtr.Zero, 0, 0, rect.Right, rect.Bottom, SwpNoZOrder | SwpNoActivate | SwpAsyncWindowPos);
        }
    }

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        _container = CreateWindowEx(0, ContainerClass(), "", (int)(WsChild | WsVisible | WsClipChildren), 0, 0, 1, 1,
            hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return new HandleRef(this, _container);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        DestroyWindow(hwnd.Handle);
        _container = IntPtr.Zero;
    }

    protected override void OnWindowPositionChanged(Rect rcBoundingBox)
    {
        base.OnWindowPositionChanged(rcBoundingBox);
        Fit();
    }

    private static string ContainerClass()
    {
        if (_containerClass is null)
        {
            var info = new WindowClass
            {
                Size = (uint)Marshal.SizeOf<WindowClass>(),
                WindowProc = GetProcAddress(GetModuleHandle("user32.dll"), "DefWindowProcW"),
                Instance = GetModuleHandle(null),
                Background = CreateSolidBrush(0x00100E0D),
                ClassName = "SuperLauncherGameHost",
            };
            RegisterClassEx(ref info);
            _containerClass = info.ClassName;
        }

        return _containerClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Size;
        public uint Style;
        public IntPtr WindowProc;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        public string? MenuName;
        public string ClassName;
        public IntPtr SmallIcon;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WindowClass info);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    private static extern IntPtr GetProcAddress(IntPtr module, string name);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(uint color);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style, int x, int y,
        int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr hwnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
