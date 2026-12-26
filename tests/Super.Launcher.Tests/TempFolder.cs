namespace Super.Launcher.Tests;

// A folder of its own under the temp folder, deleted with everything in it on Dispose.
// mayLinger: a player or a cancelled run may hold a file past the end of the test, so a folder that won't go is left behind.
internal class TempFolder(bool mayLinger = false) : IDisposable
{
    public string Root { get; } = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "super-launcher-test-" + Guid.NewGuid())).FullName;

    public string PathOf(string file) => Path.Combine(Root, file);

    public void Write(string file, string text) => TextFile.Write(PathOf(file), text);

    public string Read(string file) => File.ReadAllText(PathOf(file));

    public virtual void Dispose()
    {
        // A process that was just killed can hold the folder for a moment.
        const int Attempts = 50;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(Root, recursive: true);
                return;
            }
            catch (Exception exception) when (Failure.IsFile(exception) && (attempt < Attempts || mayLinger))
            {
                if (attempt == Attempts)
                {
                    return;
                }

                Thread.Sleep(100);
            }
        }
    }
}
