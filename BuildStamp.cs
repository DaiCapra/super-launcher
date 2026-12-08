using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Super.Launcher;

// Text that changes when Super's checkout or one of the game's project files changes.
public static class BuildStamp
{
    public static string Compute(RepoPaths paths)
    {
        // The two git runs take tens of milliseconds each, so they run side by side.
        var head = Task.Run(() => paths.Super is { } super ? Git(super, "rev-parse", "HEAD") : "");
        var status = Task.Run(() => paths.Super is { } engine ? Git(engine, "status", "--porcelain", "--", "src", "tools") : "");
        var files = paths.ProjectFiles.Where(File.Exists).Select(file => (file, File.GetLastWriteTimeUtc(file).Ticks)).ToList();
        // Not .Result, which would wrap a failure (no git) in an AggregateException.
        return Combine(head.GetAwaiter().GetResult(), status.GetAwaiter().GetResult(), files);
    }

    public static string Combine(string head, string status, IEnumerable<(string Path, long Ticks)> files)
    {
        var lines = new List<string>();
        lines.AddRange(Lines(head));
        lines.AddRange(Lines(status));
        lines.AddRange(files.Select(file => $"{file.Path} {file.Ticks}"));
        return string.Join("\n", lines);
    }

    // A hash of every file under the folders (bin and obj left out): its path from root, write time and size.
    // Extra lines go in first.
    public static string Sources(string root, IEnumerable<string> folders, params string[] extra)
    {
        // The listing holds each file's time and size, so a file that goes while this runs (an editor's temporary
        // one) isn't looked at again.
        var files = new List<FileInfo>();
        foreach (string folder in folders)
        {
            AddFiles(new DirectoryInfo(folder), files);
        }

        var lines = files
            .Select(info => $"{Path.GetRelativePath(root, info.FullName)}|{info.LastWriteTimeUtc.Ticks}|{info.Length}")
            .Order(StringComparer.Ordinal);
        string text = string.Join("\n", extra.Concat(lines));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static void AddFiles(DirectoryInfo folder, List<FileInfo> files)
    {
        if (!folder.Exists)
        {
            return;
        }

        files.AddRange(folder.EnumerateFiles());

        foreach (var child in folder.EnumerateDirectories())
        {
            if (!child.Name.Equals("bin", StringComparison.OrdinalIgnoreCase) && !child.Name.Equals("obj", StringComparison.OrdinalIgnoreCase))
            {
                AddFiles(child, files);
            }
        }
    }

    public static string Read(string file) => File.Exists(file) ? File.ReadAllText(file) : "";

    public static void Write(string file, string stamp)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, stamp);
    }

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0);

    internal static string Git(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("-C");
        start.ArgumentList.Add(folder);
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var git = Process.Start(start)!;
        string output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return output;
    }
}
