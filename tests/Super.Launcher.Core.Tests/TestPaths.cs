namespace Super.Launcher.Tests;

internal static class TestPaths
{
    // A Windows path as this system writes it: C:\repo\a stays itself on Windows and is /c/repo/a elsewhere. Relative
    // paths just get this system's separators.
    public static string P(string windows)
    {
        if (OperatingSystem.IsWindows())
        {
            return windows;
        }

        string path = windows.Replace('\\', '/');
        return path.Length >= 2 && path[1] == ':' ? "/" + char.ToLowerInvariant(path[0]) + path[2..] : path;
    }
}
