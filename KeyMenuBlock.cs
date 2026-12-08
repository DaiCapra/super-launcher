using System.Windows;
using System.Windows.Interop;

namespace Super.Launcher;

// Keeps F10 and a lone Alt from opening the window's menu. Pressed in the embedded game, Windows passes them up to
// the launcher as a key-menu command, and the menu loop it starts takes the keyboard from the game until the key is
// pressed again. The launcher has no menu bar to open. Alt with a key (Alt+Space, the system menu) still gets through.
public static class KeyMenuBlock
{
    private const int WmSysCommand = 0x0112;
    private const int ScKeyMenu = 0xF100;

    public static void Install(Window window)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        HwndSource.FromHwnd(handle).AddHook(Hook);
    }

    // Whether the message is the key-menu command with no key beside it.
    public static bool Blocks(int message, IntPtr wParam, IntPtr lParam) =>
        message == WmSysCommand && ((int)wParam.ToInt64() & 0xFFF0) == ScKeyMenu && lParam == IntPtr.Zero;

    private static IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        handled = Blocks(message, wParam, lParam);
        return IntPtr.Zero;
    }
}
