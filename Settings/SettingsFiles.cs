namespace Super.Launcher;

// The open settings files, shared by the tabs so one tab sees another's edits. Edits are written once they've been
// idle for a moment, like Sparrow's settings window.
internal sealed class SettingsFiles
{
    private readonly string _root;
    private readonly Dictionary<string, SettingsDocument> _open = new(StringComparer.OrdinalIgnoreCase);
    private readonly SaveLater _save;

    public SettingsFiles(string root, TimeSpan? idle = null)
    {
        _root = root;
        _save = new SaveLater(idle ?? TimeSpan.FromMilliseconds(300),
            () => _open.Values.Where(document => document.Dirty).Select(document => (document.Path, (Action)document.Save)),
            message => Failed?.Invoke(message));
    }

    // A file couldn't be written, with the message.
    public event Action<string>? Failed;

    // An edit is waiting for the idle moment before it's written.
    public bool Pending => _save.Pending;

    public string FullPath(string file) => Path.GetFullPath(Path.Combine(_root, file));

    // The open document for file, read again when it changed on disk with no edits pending. Throws when it can't be
    // read; a missing file is FileNotFoundException.
    public SettingsDocument Open(string file)
    {
        string path = FullPath(file);
        if (_open.TryGetValue(path, out var open) && !(open.ChangedOnDisk && !open.Dirty))
        {
            return open;
        }

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"{file} doesn't exist.", path);
        }

        var document = SettingsDocument.Load(path);
        _open[path] = document;
        return document;
    }

    public void Add(SettingsDocument document)
    {
        _open[document.Path] = document;
        Edited();
    }

    // Restarts the wait before writing.
    public void Edited() => _save.Edited();

    public void Flush() => _save.Flush();
}
