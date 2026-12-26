using System.ComponentModel;
using System.IO;

namespace Super.Launcher;

// The failures the launcher expects and reports rather than crashes on, for exception filters.
public static class Failure
{
    // A file or folder that is missing, locked or not allowed.
    public static bool IsFile(Exception exception) => exception is IOException or UnauthorizedAccessException;

    // A program that didn't start, or a process that had already ended.
    public static bool IsProcess(Exception exception) => exception is Win32Exception or InvalidOperationException;

    // What a run reports when a file or a process it needs fails it.
    public static bool IsRun(Exception exception) => IsFile(exception) || exception is Win32Exception;

    // A typed path that can't be one.
    public static bool IsPath(Exception exception) => exception is ArgumentException or NotSupportedException;
}
