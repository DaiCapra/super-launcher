using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Super.Launcher;

// A child window in another process receives its own keyboard input, outside WPF's routed events.
internal sealed class GameShortcut : IDisposable
{
    private const int KeyboardHook = 13;
    private const int KeyDown = 0x100;
    private const int KeyUp = 0x101;
    private const int SystemKeyDown = 0x104;
    private const int SystemKeyUp = 0x105;
    private readonly MainWindow _window;
    private readonly Func<bool> _enabled;
    private readonly Action _stop;
    private readonly HookProc _callback;
    private readonly IntPtr _hook;
    private bool _consumed;

    public GameShortcut(MainWindow window, Func<bool> enabled, Action stop)
    {
        _window = window;
        _enabled = enabled;
        _stop = stop;
        _callback = HandleKey;
        _hook = SetWindowsHookEx(KeyboardHook, _callback, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    private IntPtr HandleKey(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            int kind = message.ToInt32();
            int key = Marshal.ReadInt32(data);
            short shortcut = VkKeyScanEx('§', GetKeyboardLayout(0));
            if (shortcut != -1 && key == (shortcut & 0xff))
            {
                if ((kind == KeyUp || kind == SystemKeyUp) && _consumed)
                {
                    _consumed = false;
                    return (IntPtr)1;
                }
                if ((kind == KeyDown || kind == SystemKeyDown) && (_consumed ||
                    (GetForegroundWindow() == new WindowInteropHelper(_window).Handle && _enabled() && ModifiersMatch(shortcut))))
                {
                    if (!_consumed)
                    {
                        _consumed = true;
                        _window.Dispatcher.BeginInvoke(_stop);
                    }
                    return (IntPtr)1;
                }
            }
        }
        return CallNextHookEx(_hook, code, message, data);
    }

    private static bool ModifiersMatch(short shortcut)
    {
        int modifiers = (shortcut >> 8) & 7;
        return Down(0x10) == ((modifiers & 1) != 0)
            && Down(0x11) == ((modifiers & 2) != 0)
            && Down(0x12) == ((modifiers & 4) != 0);
    }

    private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    public void Dispose() => UnhookWindowsHookEx(_hook);
    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScanEx(char character, IntPtr layout);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
