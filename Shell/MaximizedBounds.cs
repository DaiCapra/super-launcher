using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Win32;
using static Super.Launcher.Native;

namespace Super.Launcher;

// Where a borderless window goes when maximized, on Windows. Avalonia keeps a maximized window in the monitor's work
// area, above the taskbar, which is the default. When coverTaskbar says so, the window fills the whole monitor and is
// kept topmost while maximized, so the taskbar doesn't draw over it. Avalonia sets the maximized rectangle itself, in
// WM_WINDOWPOSCHANGING, after the usual WM_GETMINMAXINFO, so both are answered here. Elsewhere this does nothing.
public sealed class MaximizedBounds
{
    private const uint WmGetMinMaxInfo = 0x0024;
    private const uint WmWindowPosChanging = 0x0046;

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
            || Area(handle.Handle) is not { } area)
        {
            return;
        }

        SetWindowPos(handle.Handle, IntPtr.Zero, area.Left, area.Top, area.Width, area.Height, SwpNoZOrder | SwpNoActivate);
    }

    // The area a maximized window fills: the whole monitor it's on. Null while the work area is right, which Avalonia does.
    private ScreenRect? Area(IntPtr window)
    {
        if (!_coverTaskbar())
        {
            return null;
        }

        var monitor = MonitorFromWindow(window, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) ? info.Monitor : null;
    }

    private IntPtr Hook(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmGetMinMaxInfo)
        {
            var minMax = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            _frame = Math.Max(0, -minMax.MaxPosition.X);
            if (Area(hwnd) is not { } area)
            {
                return IntPtr.Zero;
            }

            minMax.MaxPosition = new Point32 { X = -_frame, Y = -_frame };
            minMax.MaxSize = new Point32 { X = area.Width + 2 * _frame, Y = area.Height + 2 * _frame };
            Marshal.StructureToPtr(minMax, lParam, true);
            handled = true;
        }
        else if (message == WmWindowPosChanging && (GetWindowLongPtr(hwnd, GwlStyle).ToInt64() & WsMaximize) != 0
            && Area(hwnd) is { } cover)
        {
            var position = Marshal.PtrToStructure<WindowPos>(lParam);
            if ((position.Flags & (SwpNoMove | SwpNoSize)) != (SwpNoMove | SwpNoSize))
            {
                position.X = cover.Left - _frame;
                position.Y = cover.Top - _frame;
                position.Width = cover.Width + 2 * _frame;
                position.Height = cover.Height + 2 * _frame;
                Marshal.StructureToPtr(position, lParam, false);
                handled = true;
            }
        }

        return IntPtr.Zero;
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
