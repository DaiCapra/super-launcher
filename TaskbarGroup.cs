using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Super.Launcher;

// Windows keeps the buttons of windows that share an application id side by side on the taskbar. The launcher takes one
// per game and hands it to the game, whose button then appears right of the launcher's. Windows only.
internal static class TaskbarGroup
{
    public const string Variable = "SUPER_LAUNCHER_APP_ID";

    public static string Id(GameProfile profile) => "Super.Launcher." + profile.Name.Replace(" ", "");

    // Must run before the first window is shown.
    [SupportedOSPlatform("windows")]
    public static void Join(GameProfile profile) => SetCurrentProcessExplicitAppUserModelID(Id(profile));

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
}
