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
        var head = Task.Run(() => paths.Super is { } super ? CommittedInputs(super) : "");
        // Every untracked file is listed, not just its folder, so each gets its own time. -z ends each entry with a
        // NUL and leaves names as they are, where lines would quote and escape some.
        var status = Task.Run(() => paths.Super is { } engine
            ? WithFileTimes(engine, Git(engine, ["status", "--porcelain", "-z", "--untracked-files=all", "--", .. EngineInputs]))
            : "");
        var files = paths.ProjectFiles.Where(File.Exists).Select(file => (file, File.GetLastWriteTimeUtc(file).Ticks)).ToList();
        // Not .Result, which would wrap a failure (no git) in an AggregateException.
        return Combine(head.GetAwaiter().GetResult(), status.GetAwaiter().GetResult(), files);
    }

    // What a game's build reads in the Super checkout. A change anywhere else (docs, tests, examples) needs no build.
    private static readonly string[] EngineInputs =
        ["src", "tools", "third_party", "Directory.Build.props", "global.json"];

    // The committed hash of each input, a line each. Unlike the commit's own hash, it stays the same when a commit
    // changes none of them. An input Super doesn't have is left out.
    internal static string CommittedInputs(string super) => Git(super, ["ls-tree", "HEAD", "--", .. EngineInputs]);

    public static string Combine(string head, string status, IEnumerable<(string Path, long Ticks)> files) =>
        string.Join("\n", Lines(head).Concat(Lines(status)).Concat(files.Select(file => $"{file.Path} {file.Ticks}")));

    // The entries of git status --porcelain -z, a line each, with the file's write time and size after it. The status
    // alone stays the same when a file that is already modified is edited again.
    public static string WithFileTimes(string folder, string status)
    {
        var lines = new List<string>();
        string[] entries = status.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < entries.Length; i++)
        {
            string entry = entries[i];
            var file = new FileInfo(Path.Combine(folder, entry.Length > 3 ? entry[3..] : ""));
            lines.Add(file.Exists ? $"{entry}|{TimeAndSize(file)}" : entry);
            // A rename or a copy is followed by an entry of its own for the old name.
            if (entry[0] is 'R' or 'C' || (entry.Length > 1 && entry[1] is 'R' or 'C'))
            {
                i++;
            }
        }

        return string.Join("\n", lines);
    }

    private static string TimeAndSize(FileInfo file) => $"{file.LastWriteTimeUtc.Ticks}|{file.Length}";

    internal static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // A hash of every file under the folders (bin and obj left out): its path from root, write time and size.
    // Extra lines go in first.
    public static string Sources(string root, IEnumerable<string> folders, params string[] extra) => Sources(root, folders, [], extra);

    // The same, without the excluded folders.
    public static string Sources(string root, IEnumerable<string> folders, IEnumerable<string> excluded, string[] extra)
    {
        var skipped = excluded.Select(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))).ToHashSet(Platform.PathComparer);
        // The listing holds each file's time and size, so a file that goes while this runs (an editor's temporary
        // one) isn't looked at again.
        var lines = folders
            .SelectMany(folder => Files(new DirectoryInfo(folder), skipped))
            .Select(info => $"{Path.GetRelativePath(root, info.FullName)}|{TimeAndSize(info)}")
            .Order(StringComparer.Ordinal);
        return Hash(string.Join("\n", extra.Concat(lines)));
    }

    private static IEnumerable<FileInfo> Files(DirectoryInfo folder, HashSet<string> skipped) => folder.Exists
        ? folder.EnumerateFiles().Concat(folder.EnumerateDirectories()
            .Where(child => !IsBuildOutput(child.Name) && !skipped.Contains(child.FullName))
            .SelectMany(child => Files(child, skipped)))
        : [];

    private static bool IsBuildOutput(string name) =>
        name.Equals("bin", StringComparison.OrdinalIgnoreCase) || name.Equals("obj", StringComparison.OrdinalIgnoreCase);

    public static string Read(string file) => File.Exists(file) ? File.ReadAllText(file) : "";

    public static void Write(string file, string stamp) => TextFile.Write(file, stamp);

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0);

    internal static string Git(string folder, params string[] arguments) => ProgramOutput.Read("git", ["-C", folder, .. arguments]);
}
