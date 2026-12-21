using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Super.Launcher;

public enum HostOs
{
    Windows,
    MacOS,
    Linux,
}

// What differs between Windows, macOS and Linux, in one place. The members that take an OS are pure, so tests can try
// every system; the ones without use the system the launcher runs on.
public static class Platform
{
    public static HostOs Current { get; } = OperatingSystem.IsWindows() ? HostOs.Windows
        : OperatingSystem.IsMacOS() ? HostOs.MacOS
        : HostOs.Linux;

    // ".exe" on Windows, nothing elsewhere.
    public static string ExecutableSuffix => ExecutableSuffixFor(Current);

    public static string ExecutableSuffixFor(HostOs os) => os == HostOs.Windows ? ".exe" : "";

    // The runtime identifier a game is published for: win-x64, linux-x64, osx-arm64 and so on.
    public static string PublishRuntimeId => PublishRuntimeIdFor(Current, RuntimeInformation.OSArchitecture);

    public static string PublishRuntimeIdFor(HostOs os, Architecture architecture)
    {
        // Games ship as x64 on Windows, which ARM machines run too.
        if (os == HostOs.Windows)
        {
            return "win-x64";
        }

        string system = os == HostOs.MacOS ? "osx" : "linux";
        string cpu = architecture.ToString().ToLowerInvariant();
        return $"{system}-{cpu}";
    }

    // Windows and macOS ignore the case of a file name (usually); Linux doesn't.
    public static StringComparison PathComparison => PathComparisonFor(Current);

    public static StringComparison PathComparisonFor(HostOs os) =>
        os == HostOs.Linux ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static StringComparer PathComparer => PathComparerFor(Current);

    public static StringComparer PathComparerFor(HostOs os) =>
        os == HostOs.Linux ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    // The id of the process that started process, or null when it can't be read.
    public static int? ParentId(Process process)
    {
        try
        {
            return Current switch
            {
                HostOs.Windows => WindowsParentId(process.Handle),
                HostOs.Linux => ParentIdFromStat(File.ReadAllText($"/proc/{process.Id}/stat")),
                _ => MacParentId(process.Id),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    // The parent id in the text of /proc/<pid>/stat: "pid (name) state ppid ...". The name may hold spaces and
    // parentheses, so the fields are read from after the last ')'.
    public static int? ParentIdFromStat(string stat)
    {
        int close = stat.LastIndexOf(')');
        if (close < 0)
        {
            return null;
        }

        string[] fields = stat[(close + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return fields.Length >= 2 && int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : null;
    }

    // Shows a folder in the file manager.
    public static void OpenFolder(string folder)
    {
        switch (Current)
        {
            case HostOs.Windows:
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
                break;
            case HostOs.MacOS:
                Process.Start(new ProcessStartInfo("open") { ArgumentList = { folder }, UseShellExecute = false });
                break;
            default:
                Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { folder }, UseShellExecute = false });
                break;
        }
    }

    // Shows a file selected in its folder. Linux has no common way to select a file, so it opens the folder.
    public static void Reveal(string file)
    {
        switch (Current)
        {
            case HostOs.Windows:
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { $"/select,{file}" } });
                break;
            case HostOs.MacOS:
                Process.Start(new ProcessStartInfo("open") { ArgumentList = { "-R", file }, UseShellExecute = false });
                break;
            default:
                OpenFolder(Path.GetDirectoryName(file) ?? file);
                break;
        }
    }

    // Opens a file in the program the system has for it.
    public static void OpenFile(string file)
    {
        switch (Current)
        {
            case HostOs.Windows:
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                break;
            case HostOs.MacOS:
                Process.Start(new ProcessStartInfo("open") { ArgumentList = { file }, UseShellExecute = false });
                break;
            default:
                Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { file }, UseShellExecute = false });
                break;
        }
    }

    // Opens file at line in the editor, a command such as "code". On Windows that is often a .cmd file, which needs cmd.
    public static void StartEditor(string editor, string file, int line) =>
        Process.Start(EditorStart(Current, editor, file, line));

    public static ProcessStartInfo EditorStart(HostOs os, string editor, string file, int line)
    {
        var info = os == HostOs.Windows
            ? new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", editor } }
            : new ProcessStartInfo(editor);
        info.ArgumentList.Add("-g");
        info.ArgumentList.Add($"{file}:{line}");
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        return info;
    }

    // Whether a program, such as "ffmpeg", is in a folder on the PATH.
    public static bool OnPath(string program) =>
        OnPath(program, Environment.GetEnvironmentVariable("PATH"), ExecutableSuffix);

    public static bool OnPath(string program, string? path, string suffix) => (path ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Any(folder => File.Exists(Path.Combine(folder, program + suffix)));

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasicInformation
    {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int informationClass,
        out ProcessBasicInformation information, int length, out int returned);

    private static int? WindowsParentId(IntPtr process) =>
        NtQueryInformationProcess(process, 0, out var information, Marshal.SizeOf<ProcessBasicInformation>(), out _) == 0
            ? (int)information.InheritedFromUniqueProcessId
            : null;

    // macOS has no /proc; ps is on every Mac and prints just the number.
    private static int? MacParentId(int id)
    {
        var start = new ProcessStartInfo("ps") { ArgumentList = { "-o", "ppid=", "-p", id.ToString(CultureInfo.InvariantCulture) } };
        start.RedirectStandardOutput = true;
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        using var ps = Process.Start(start);
        if (ps is null)
        {
            return null;
        }

        string output = ps.StandardOutput.ReadToEnd();
        ps.WaitForExit();
        return int.TryParse(output.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int parent) ? parent : null;
    }
}
