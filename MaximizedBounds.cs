using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Win32;

namespace Super.Launcher;

// Where a borderless window goes when maximized, on Windows. Avalonia keeps a maximized window in the monitor's work
// area, above the taskbar, which is the default. When coverTaskbar says so, the window fills the whole monitor and is
// kept topmost while maximized, so the taskbar doesn't draw over it. Avalonia sets the maximized rectangle itself, in
// WM_WINDOWPOSCHANGING, after the usual WM_GETMINMAXINFO, so both are answered here. Elsewhere this does nothing.
public sealed class MaximizedBounds
{
    private const uint WmGetMinMaxInfo = 0x0024;
    private const uint WmWindowPosChanging = 0x0046;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const int GwlStyle = -16;
    private const long WsMaximize = 0x01000000;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint MonitorDefaultToNearest = 2;

    private readonly Window _window;
    private readonly Func<bool> _coverTaskbar;
    private readonly bool _native;

    // How far a maximized window's frame reaches beyond the monitor. Windows says so in its own answer to
    // WM_GETMINMAXINFO, which comes before the window is placed.
    private int _frame;

    public MaximizedBounds(Window window, Func<bool> coverTaskbar)
    {
        _window = window;
        _coverTaskbar = coverTaskbar;
        // The hook is kept with the window and runs once it has a Windows handle, which it may not have yet; a window
        // with none, as in a test, never calls it.
        _native = OperatingSystem.IsWindows();
        if (_native)
        {
            Win32Properties.AddWndProcHookCallback(window, Hook);
        }

        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty)
            {
                Apply();
            }
        };
    }

    // Re-applies the setting, re-maximizing if the window is maximized now.
    public void Apply()
    {
        bool maximized = _window.WindowState == WindowState.Maximized;
        _window.Topmost = maximized && _coverTaskbar();
        if (!_native || !maximized || !_coverTaskbar() || _window.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } handle
            || Area(handle.Handle) is not (var area, _))
        {
            return;
        }

        SetWindowPos(handle.Handle, IntPtr.Zero, area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top, SwpNoZOrder | SwpNoActivate);
    }

    // The area a maximized window fills, and the monitor it's on. Null while the work area is right, which Avalonia does.
    private (ScreenRect Area, ScreenRect Monitor)? Area(IntPtr window)
    {
        if (!_coverTaskbar())
        {
            return null;
        }

        var monitor = MonitorFromWindow(window, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) ? (info.Monitor, info.Monitor) : null;
    }

    private IntPtr Hook(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmGetMinMaxInfo)
        {
            var minMax = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            _frame = Math.Max(0, -minMax.MaxPosition.X);
            if (Area(hwnd) is not (var area, var monitor))
            {
                return IntPtr.Zero;
            }

            minMax.MaxPosition = new Point32 { X = area.Left - monitor.Left - _frame, Y = area.Top - monitor.Top - _frame };
            minMax.MaxSize = new Point32 { X = area.Right - area.Left + 2 * _frame, Y = area.Bottom - area.Top + 2 * _frame };
            Marshal.StructureToPtr(minMax, lParam, true);
            handled = true;
        }
        else if (message == WmWindowPosChanging && (GetWindowLongPtr(hwnd, GwlStyle).ToInt64() & WsMaximize) != 0
            && Area(hwnd) is (var cover, _))
        {
            var position = Marshal.PtrToStructure<WindowPos>(lParam);
            if ((position.Flags & (SwpNoMove | SwpNoSize)) != (SwpNoMove | SwpNoSize))
            {
                position.X = cover.Left - _frame;
                position.Y = cover.Top - _frame;
                position.Width = cover.Right - cover.Left + 2 * _frame;
                position.Height = cover.Bottom - cover.Top + 2 * _frame;
                Marshal.StructureToPtr(position, lParam, false);
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public ScreenRect Monitor;
        public ScreenRect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr Window;
        public IntPtr InsertAfter;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public Point32 Reserved;
        public Point32 MaxSize;
        public Point32 MaxPosition;
        public Point32 MinTrackSize;
        public Point32 MaxTrackSize;
    }
}
