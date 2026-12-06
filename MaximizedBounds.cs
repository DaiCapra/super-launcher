using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using static Super.Launcher.Native;

namespace Super.Launcher;

// Where a borderless window goes when maximized. Without this, Windows maximizes it over the whole monitor with an
// overhang, so the taskbar covers its bottom edge. It fills the work area instead, or the whole monitor when
// coverTaskbar says so; then the window is also kept topmost while maximized, so the taskbar doesn't draw over it.
public sealed class MaximizedBounds
{
    private const int WmGetMinMaxInfo = 0x0024;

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
        var handle = new WindowInteropHelper(_window).Handle;
        if (maximized && Area(handle) is (var area, _))
        {
            SetWindowPos(handle, IntPtr.Zero, area.Left, area.Top, area.Width, area.Height, SwpNoZOrder | SwpNoActivate);
        }
    }

    // The area a maximized window fills, and the monitor it's on.
    private (ScreenRect Area, ScreenRect Monitor)? Area(IntPtr window) =>
        MonitorOf(window) is { } info ? (_coverTaskbar() ? info.Monitor : info.Work, info.Monitor) : null;

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmGetMinMaxInfo || Area(hwnd) is not (var area, var monitor))
        {
            return IntPtr.Zero;
        }

        var minMax = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        minMax.MaxPosition = new Point32 { X = area.Left - monitor.Left, Y = area.Top - monitor.Top };
        minMax.MaxSize = new Point32 { X = area.Width, Y = area.Height };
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
}
