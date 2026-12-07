using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using static Super.Launcher.Native;

namespace Super.Launcher;

// The Game tab's window for a game to open inside: its handle goes to the game as --parent-window, and the game's
// window, a child of it, is kept the size of the host.
public sealed class GameHost : HwndHost
{
    private const long WsChild = 0x40000000;
    private const long WsVisible = 0x10000000;
    private const long WsClipChildren = 0x02000000;

    // A window class painted near black, so the host doesn't flash the system's light grey while no game is in it.
    private static string? _containerClass;

    private IntPtr _container;

    // The handle to give the game, or zero until the host is on screen.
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
        if (!TakesFocus || !HasGame || GetForegroundWindow() != GetAncestor(game, 2))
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

    // Async: the game handles its resize (and rebuilds its swapchain) on its own thread, so the launcher doesn't wait
    // for it, which froze the launcher while maximizing.
    public void Fit()
    {
        if (Game is var game && game != IntPtr.Zero && GetClientRect(_container, out var area))
        {
            SetWindowPos(game, IntPtr.Zero, 0, 0, area.Width, area.Height, SwpNoZOrder | SwpNoActivate | SwpAsyncWindowPos);
        }
    }

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        _container = CreateWindowEx(0, ContainerClass(), "", (int)(WsChild | WsVisible | WsClipChildren), 0, 0, 1, 1,
            hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return new HandleRef(this, _container);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        DestroyWindow(hwnd.Handle);
        _container = IntPtr.Zero;
    }

    protected override void OnWindowPositionChanged(Rect rcBoundingBox)
    {
        base.OnWindowPositionChanged(rcBoundingBox);
        Fit();
    }

    private static string ContainerClass()
    {
        if (_containerClass is null)
        {
            var info = new WindowClass
            {
                Size = (uint)Marshal.SizeOf<WindowClass>(),
                WindowProc = GetProcAddress(GetModuleHandle("user32.dll"), "DefWindowProcW"),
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
