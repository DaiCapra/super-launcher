using Avalonia.Threading;

namespace Super.Launcher;

// Watches a file that may not be there yet, and calls changed on the UI thread once writes to it, from here or
// elsewhere, have settled. The constructor makes the file's folder, and throws when it can't be watched.
internal sealed class SettledFileWatch : IDisposable
{
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly FileSystemWatcher _watcher;

    public SettledFileWatch(string file, Action changed)
    {
        _settle.Tick += (_, _) =>
        {
            _settle.Stop();
            changed();
        };
        string folder = Path.GetDirectoryName(file)!;
        Directory.CreateDirectory(folder);
        _watcher = new FileSystemWatcher(folder, Path.GetFileName(file))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        _watcher.Changed += OnChanged;
        _watcher.Created += OnChanged;
        _watcher.Renamed += OnChanged;
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _settle.Stop();
    }

    // Each write starts the wait again.
    private void OnChanged(object sender, FileSystemEventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        _settle.Stop();
        _settle.Start();
    });
}
