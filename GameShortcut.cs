using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using static Super.Launcher.Native;

namespace Super.Launcher;

// Routes the launcher's shortcuts even while the Game tab's native child window owns keyboard focus or is closing:
// § toggles Play and Stop on the Game tab, and Ctrl+Tab switches tabs anywhere in the launcher. Windows only: the hook
// is a system-wide one, which the launcher's own window never sees keys through while the game has them. Elsewhere the
// window handles the same keys itself (see MainWindow).
internal sealed class GameShortcut : IDisposable
{
    private const int KeyboardHook = 13;
    private const int KeyDown = 0x100;
    private const int KeyUp = 0x101;
    private const int SystemKeyDown = 0x104;
    private const int SystemKeyUp = 0x105;
    private const int TabKey = 0x09;
    private const int ShiftKey = 0x10;
    private const int ControlKey = 0x11;
    private const int AltKey = 0x12;
    private const int ShiftBit = 1;
    private const int ControlBit = 2;
    private const int AltBit = 4;
    private readonly Func<IntPtr> _window;
    private readonly Func<bool> _enabled;
    private readonly HookProc _callback;
    private readonly IntPtr _hook;
    private readonly Shortcut _togglePlay;
    private readonly Shortcut _switchTab;
    private short _sectionScan;

    // window is the launcher's top-level handle. The hook calls back on the thread that made it, the UI thread.
    public GameShortcut(Func<IntPtr> window, Func<bool> enabled, Action togglePlay, Action switchTab)
    {
        _window = window;
        _enabled = enabled;
        _togglePlay = new Shortcut(SectionFires, togglePlay, repeats: false);
        _switchTab = new Shortcut(TabFires, switchTab, repeats: true);
        _callback = HandleKey;
        _hook = SetWindowsHookEx(KeyboardHook, _callback, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    private IntPtr HandleKey(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            int kind = message.ToInt32();
            int key = Marshal.ReadInt32(data);
            bool down = kind == KeyDown || kind == SystemKeyDown;
            bool up = kind == KeyUp || kind == SystemKeyUp;
            _sectionScan = VkKeyScanEx('§', GetKeyboardLayout(0));
            bool section = _sectionScan != -1 && key == (_sectionScan & 0xff);
            if (_switchTab.Handle(key == TabKey, down, up) || _togglePlay.Handle(section, down, up))
            {
                return (IntPtr)1;
            }
        }
        return CallNextHookEx(_hook, code, message, data);
    }

    // § toggles Play only on the Game tab, with the layout's own modifiers.
    private bool SectionFires() => LauncherInFront() && _enabled() && ModifiersMatch(_sectionScan);

    private bool TabFires() => Down(ControlKey) && LauncherInFront();

    private static bool ModifiersMatch(short shortcut)
    {
        int modifiers = (shortcut >> 8) & 7;
        return Down(ShiftKey) == ((modifiers & ShiftBit) != 0)
            && Down(ControlKey) == ((modifiers & ControlBit) != 0)
            && Down(AltKey) == ((modifiers & AltBit) != 0);
    }

    // One shortcut's swallow state: a firing key-down is swallowed and its action posted to the UI thread once;
    // while the key is held, auto-repeat key-downs are swallowed too (and fire again if repeats), and the key-up is swallowed.
    private sealed class Shortcut(Func<bool> fires, Action action, bool repeats)
    {
        private bool _consumed;

        // Returns true when the key event is swallowed.
        public bool Handle(bool matches, bool down, bool up)
        {
            if (!matches)
            {
                return false;
            }
            if (up && _consumed)
            {
                _consumed = false;
                return true;
            }
            if (!down)
            {
                return false;
            }
            if (_consumed && !repeats)
            {
                return true;
            }
            if (!fires())
            {
                return _consumed;
            }
            _consumed = true;
            Dispatcher.UIThread.Post(action);
            return true;
        }
    }

    // The game's window is a child of the launcher's, so the foreground window is the launcher's while it has focus.
    private bool LauncherInFront() => _window() is var window && window != IntPtr.Zero && GetForegroundWindow() == window;
    private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    public void Dispose() => UnhookWindowsHookEx(_hook);
    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScanEx(char character, IntPtr layout);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
}
