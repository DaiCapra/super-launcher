using Avalonia.Controls;
using Avalonia.Win32;

namespace Super.Launcher;

// Keeps F10 and a lone Alt from opening the window's menu. Pressed in the embedded game, Windows passes them up to
// the launcher as a key-menu command, and the menu loop it starts takes the keyboard from the game until the key is
// pressed again. The launcher has no menu bar to open. Alt with a key (Alt+Space, the system menu) still gets through.
// Windows only: elsewhere the game has its own window and there is nothing to block.
public static class KeyMenuBlock
{
    private const int WmSysCommand = 0x0112;
    private const int ScKeyMenu = 0xF100;

    public static void Install(Window window)
    {
        if (OperatingSystem.IsWindows())
        {
            Win32Properties.AddWndProcHookCallback(window, Hook);
        }
    }

    // Whether the message is the key-menu command with no key beside it.
    public static bool Blocks(int message, IntPtr wParam, IntPtr lParam) =>
        message == WmSysCommand && ((int)wParam.ToInt64() & 0xFFF0) == ScKeyMenu && lParam == IntPtr.Zero;

    private static IntPtr Hook(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Never clears it: the hooks of a window share one flag, and another's handled message stays handled.
        if (Blocks((int)message, wParam, lParam))
        {
            handled = true;
        }

        return IntPtr.Zero;
    }
}
