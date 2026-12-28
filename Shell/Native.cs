using System.Runtime.InteropServices;

namespace Super.Launcher;

// The Windows calls the launcher makes, in one place. Every caller checks OperatingSystem.IsWindows() first: on Linux
// and macOS none of these exist, and nothing here is reached.
internal static class Native
{
    public const int GwlStyle = -16;
    public const uint GwChild = 5;
    public const uint GaRoot = 2;
    public const uint SwpNoSize = 0x0001;
    public const uint SwpNoMove = 0x0002;
    public const uint SwpNoZOrder = 0x0004;
    public const uint SwpNoActivate = 0x0010;
    public const uint SwpAsyncWindowPos = 0x4000;
    public const uint WmSize = 0x0005;
    public const uint WmGetMinMaxInfo = 0x0024;
    public const uint WmWindowPosChanging = 0x0046;
    public const uint WmNcHitTest = 0x0084;
    public const uint WmKeyDown = 0x0100;
    public const uint WmKeyUp = 0x0101;
    public const uint WmSysKeyDown = 0x0104;
    public const uint WmSysKeyUp = 0x0105;
    public const uint WmSysCommand = 0x0112;
    public const int ScKeyMenu = 0xF100;
    public const int HtTransparent = -1;
    public const int WhKeyboardLl = 13;
    public const int StdInputHandle = -10;
    public const uint HandleFlagInherit = 1;
    public const uint MonitorDefaultToNearest = 2;
    public const long WsMaximize = 0x01000000;
    public const long WsChild = 0x40000000;
    public const long WsVisible = 0x10000000;
    public const long WsClipChildren = 0x02000000;

    // The window procedure of the game's container, kept in a static field by its owner so it isn't collected.
    public delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    // The callback of a keyboard hook, kept in a field by its owner for the same reason.
    public delegate IntPtr HookProcedure(int code, IntPtr message, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    public struct ScreenRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly int Width => Right - Left;

        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        public int Size;
        public ScreenRect Monitor;
        public ScreenRect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    // What WM_GETMINMAXINFO points to.
    [StructLayout(LayoutKind.Sequential)]
    public struct MinMaxInfo
    {
        public ScreenPoint Reserved;
        public ScreenPoint MaxSize;
        public ScreenPoint MaxPosition;
        public ScreenPoint MinTrackSize;
        public ScreenPoint MaxTrackSize;
    }

    // What WM_WINDOWPOSCHANGING points to.
    [StructLayout(LayoutKind.Sequential)]
    public struct WindowPos
    {
        public IntPtr Window;
        public IntPtr InsertAfter;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WindowClass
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

    // Whether the window has a style bit, such as WsVisible.
    public static bool HasStyle(IntPtr window, long style) => (GetWindowLongPtr(window, GwlStyle).ToInt64() & style) != 0;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern ushort RegisterClassEx(ref WindowClass info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style, int x, int y,
        int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    public static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll")]
    public static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindow(IntPtr window, uint command);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll")]
    public static extern IntPtr SetFocus(IntPtr window);

    [DllImport("user32.dll")]
    public static extern IntPtr GetFocus();

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern IntPtr GetAncestor(IntPtr window, uint flags);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    public static extern bool AttachThreadInput(uint attach, uint attachTo, bool attachInput);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    public static extern bool GetClientRect(IntPtr window, out ScreenRect rect);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr GetModuleHandle(string? name);

    [DllImport("kernel32.dll")]
    public static extern IntPtr GetStdHandle(int handle);

    [DllImport("kernel32.dll")]
    public static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);

    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateSolidBrush(uint color);

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll")]
    public static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int id, HookProcedure callback, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    public static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll")]
    public static extern IntPtr GetKeyboardLayout(uint thread);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern short VkKeyScanEx(char character, IntPtr layout);

    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int key);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    [DllImport("ole32.dll")]
    public static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr result);
}
