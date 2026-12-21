using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;

namespace Super.Launcher.Tests;

public sealed class GameHostTests
{
    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr window);

    // An embedded game ends when its window is destroyed. Avalonia closes its window and the launcher exits before the
    // container goes, which left the game running with no window, so the launcher destroys the container itself.
    [AvaloniaFact]
    public void DestroyRemovesTheContainerAndItsChildWhileTheParentStands()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");
        var host = new GameHost();
        var parent = Native.CreateWindowEx(0, "STATIC", "", unchecked((int)0x80000000), 0, 0, 10, 10, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero, parent);
        try
        {
            var create = typeof(GameHost).GetMethod("CreateNativeControlCore", BindingFlags.Instance | BindingFlags.NonPublic)!;
            create.Invoke(host, [new PlatformHandle(parent, "HWND")]);
            var container = host.Container;
            // A game's window, as a child of the container.
            var child = Native.CreateWindowEx(0, "STATIC", "", 0x40000000 | 0x10000000, 0, 0, 1, 1, container, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Assert.True(IsWindow(container));
            Assert.True(IsWindow(child));
            Assert.True(IsWindow(parent));

            host.Destroy();

            Assert.False(IsWindow(container));
            Assert.False(IsWindow(child));
            Assert.True(IsWindow(parent));
            Assert.Equal(IntPtr.Zero, host.Container);
            host.Destroy();
        }
        finally
        {
            Native.DestroyWindow(parent);
        }
    }
}
