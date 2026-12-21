using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;
using static Super.Launcher.Native;

namespace Super.Launcher;

// The Game tab's window for a game to open inside: its handle goes to the game as --parent-window, and the game's
// window, a child of it, is kept the size of the host. Windows only. On Linux and macOS this is an empty control: the
// engine ignores --parent-window there and the game opens its own window.
public sealed class GameHost : NativeControlHost
{
    // A window class painted near black, so the host doesn't flash the system's light grey while no game is in it.
    private static string? _containerClass;

    // Kept in a static field: the class holds only a pointer, and a collected delegate would crash the next message.
    private static WindowProcedure? _procedure;

    // The hosts by their container, for the procedure to find which one a message is for.
    private static readonly Dictionary<IntPtr, GameHost> Hosts = [];

    private IntPtr _container;

    // Whether a game can open inside the launcher on this system.
    public static bool IsSupported => OperatingSystem.IsWindows();

    // The handle to give the game, or zero until the host is on screen. NativeControlHost makes it once the host is
    // attached and laid out, and keeps it while an ancestor is hidden.
    public IntPtr Container => _container;

    // Whether FocusGame gives the game the keyboard.
    public bool TakesFocus { get; set; } = true;

    // A game hides its window when it starts closing, before it has shut down, so a hidden one counts as gone.
    public bool HasGame => Game is var game && game != IntPtr.Zero && (GetWindowLongPtr(game, GwlStyle).ToInt64() & WsVisible) != 0;

    private IntPtr Game => _container == IntPtr.Zero ? IntPtr.Zero : GetWindow(_container, GwChild);

    // Gives the keyboard to the game, as clicking it would.
    public void FocusGame()
    {
        var game = Game;
        if (!TakesFocus || !HasGame || GetForegroundWindow() != GetAncestor(game, GaRoot))
        {
            return;
        }

        // SetFocus can only target the caller's input queue. The game has its own UI thread, so join the queues
        // briefly for the handoff and detach again immediately. Do not activate a launcher in the background.
        uint currentThread = GetCurrentThreadId();
        uint gameThread = GetWindowThreadProcessId(game, out _);
        bool attached = gameThread != 0 && gameThread != currentThread && AttachThreadInput(currentThread, gameThread, true);
        try
        {
            if (gameThread == currentThread || attached)
            {
                SetFocus(game);
            }
        }
        finally
        {
            if (attached)
            {
                AttachThreadInput(currentThread, gameThread, false);
            }
        }
    }

    // After a game's window goes, Win32 keyboard focus stays on the container, which Avalonia knows nothing about, so
    // no key reaches the launcher. Gives it back to the launcher's own window. The container's parent is Avalonia's
    // intermediate window, so the top level is found as the root.
    public void ReturnFocus()
    {
        if (_container == IntPtr.Zero)
        {
            return;
        }

        var focus = GetFocus();
        if ((focus == _container || focus == IntPtr.Zero) && GetAncestor(_container, GaRoot) is var top && top != IntPtr.Zero)
        {
            SetFocus(top);
        }
    }

    // Async: the game handles its resize (and rebuilds its swapchain) on its own thread, so the launcher doesn't wait
    // for it, which froze the launcher while maximizing.
    public void Fit()
    {
        if (Game is var game && game != IntPtr.Zero && GetClientRect(_container, out var area))
        {
            SetWindowPos(game, IntPtr.Zero, 0, 0, area.Width, area.Height, SwpNoZOrder | SwpNoActivate | SwpAsyncWindowPos);
        }
    }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        if (!IsSupported)
        {
            return base.CreateNativeControlCore(parent);
        }

        _container = CreateWindowEx(0, ContainerClass(), "", (int)(WsChild | WsVisible | WsClipChildren), 0, 0, 1, 1,
            parent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Hosts[_container] = this;
        return new PlatformHandle(_container, "HWND");
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        if (!IsSupported)
        {
            base.DestroyNativeControlCore(control);
            return;
        }

        Hosts.Remove(control.Handle);
        DestroyWindow(control.Handle);
        _container = IntPtr.Zero;
    }

    // Destroys the container while the launcher's window still stands, which tells an embedded game its window is gone so
    // it ends, as WPF's HwndHost did on closing. Left to Avalonia, the window and the launcher go first and the game
    // is left running with no window.
    public void Destroy()
    {
        if (IsSupported && _container != IntPtr.Zero)
        {
            var container = _container;
            _container = IntPtr.Zero;
            Hosts.Remove(container);
            DestroyWindow(container);
        }
    }

    // Avalonia sizes the container, which resizes the game in it, as WPF's OnWindowPositionChanged did.
    private static IntPtr Procedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == WmSize && Hosts.TryGetValue(window, out var host))
        {
            host.Fit();
        }

        return DefWindowProcW(window, message, wParam, lParam);
    }

    private static string ContainerClass()
    {
        if (_containerClass is null)
        {
            _procedure = Procedure;
            var info = new WindowClass
            {
                Size = (uint)Marshal.SizeOf<WindowClass>(),
                WindowProc = Marshal.GetFunctionPointerForDelegate(_procedure),
                Instance = GetModuleHandle(null),
                Background = CreateSolidBrush(0x00100E0D),
                ClassName = "SuperLauncherGameHost",
            };
            RegisterClassEx(ref info);
            _containerClass = info.ClassName;
        }

        return _containerClass;
    }
}
