namespace Super.Launcher.Tests;

// A new, empty folder under the temp folder, deleted with everything in it on Dispose.
internal sealed class TempFolder : IDisposable
{
    public TempFolder() => Directory.CreateDirectory(Root);

    public string Root { get; } = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

    public string PathTo(string relative) => Path.Combine(Root, relative);

    // Writes text to a file under the folder, making its folders, and returns its full path.
    public string Write(string relative, string text)
    {
        string file = PathTo(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    public void Dispose()
    {
        // git makes its objects read-only, and Windows won't delete those.
        foreach (string file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }
}
