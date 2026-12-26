using Avalonia.Threading;

namespace Super.Launcher;

// Writes edited files once their edits have been idle for a moment, or at once with Flush. dirty gives each file to
// write, with what writes it; failed gets the message for one that couldn't be.
internal sealed class SaveLater
{
    private readonly Func<IEnumerable<(string Path, Action Save)>> _dirty;
    private readonly Action<string> _failed;
    private readonly DispatcherTimer _idle;

    public SaveLater(TimeSpan idle, Func<IEnumerable<(string Path, Action Save)>> dirty, Action<string> failed)
    {
        _dirty = dirty;
        _failed = failed;
        _idle = new DispatcherTimer(idle, DispatcherPriority.Background, (_, _) => Flush());
        _idle.Stop();
    }

    // An edit is waiting for the idle moment before it's written.
    public bool Pending => _idle.IsEnabled;

    // Restarts the wait before writing.
    public void Edited()
    {
        _idle.Stop();
        _idle.Start();
    }

    public void Flush()
    {
        _idle.Stop();
        foreach (var (path, save) in _dirty().ToList())
        {
            try
            {
                save();
            }
            catch (Exception e) when (Failure.IsFile(e))
            {
                _failed($"Couldn't save {path}: {e.Message}");
            }
        }
    }
}
