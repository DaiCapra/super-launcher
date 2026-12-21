using System.IO;

namespace Super.Launcher;

// The copy of a build that a game runs from, so the build's own files are never held and a build can run beside the game.
public static class RunCopy
{
    // What the game writes beside itself, which the copy neither takes from the build nor deletes.
    private static readonly string[] Kept = ["saves", "Exports"];

    // Cooked content. A running game cooks into its copy, so there a newer file stays and nothing is deleted.
    private const string Content = "content";

    // Makes destination hold what source holds, copying only the files that differ.
    public static void Update(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file);
            if (IsUnder(relative, Kept))
            {
                continue;
            }

            wanted.Add(relative);
            var from = new FileInfo(file);
            var to = new FileInfo(Path.Combine(destination, relative));
            bool same = to.Exists && (IsUnder(relative, [Content])
                ? to.LastWriteTimeUtc >= from.LastWriteTimeUtc
                : to.LastWriteTimeUtc == from.LastWriteTimeUtc && to.Length == from.Length);
            if (!same)
            {
                Directory.CreateDirectory(to.DirectoryName!);
                from.CopyTo(to.FullName, overwrite: true);
            }
        }

        foreach (string file in Directory.GetFiles(destination, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(destination, file);
            if (!wanted.Contains(relative) && !IsUnder(relative, Kept) && !IsUnder(relative, [Content]))
            {
                File.Delete(file);
            }
        }
    }

    private static bool IsUnder(string relative, string[] folders) => folders.Any(folder =>
        relative.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
}
