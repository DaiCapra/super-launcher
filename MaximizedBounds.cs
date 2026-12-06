using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Super.Launcher;

// Where a borderless window goes when maximized. Without this, Windows maximizes it over the whole monitor with an
// overhang, so the taskbar covers its bottom edge. It fills the work area instead, or the whole monitor when
// coverTaskbar says so; then the window is also kept topmost while maximized, so the taskbar doesn't draw over it.
public sealed class MaximizedBounds
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const uint MonitorDefaultToNearest = 2;

    private readonly Window _window;
    private readonly Func<bool> _coverTaskbar;

    public MaximizedBounds(Window window, Func<bool> coverTaskbar)
    {
        _window = window;
        _coverTaskbar = coverTaskbar;
        var handle = new WindowInteropHelper(window).EnsureHandle();
        HwndSource.FromHwnd(handle).AddHook(Hook);
        window.StateChanged += (_, _) => Apply();
    }

    // Re-applies the setting, re-maximizing if the window is maximized now.
    public void Apply()
    {
        bool maximized = _window.WindowState == WindowState.Maximized;
        _window.Topmost = maximized && _coverTaskbar();
        if (maximized)
        {
            var handle = new WindowInteropHelper(_window).Handle;
            var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var area = _coverTaskbar() ? info.Monitor : info.Work;
                SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top, 0x0014);
            }
        }
    }

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmGetMinMaxInfo)
        {
            return IntPtr.Zero;
        }

        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        {
            return IntPtr.Zero;
        }

        var area = _coverTaskbar() ? info.Monitor : info.Work;
        var minMax = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        minMax.MaxPosition = new Point32 { X = area.Left - info.Monitor.Left, Y = area.Top - info.Monitor.Top };
        minMax.MaxSize = new Point32 { X = area.Right - area.Left, Y = area.Bottom - area.Top };
        Marshal.StructureToPtr(minMax, lParam, true);
        handled = true;
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32
    {
        public int X;
        public int Y;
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

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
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
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
