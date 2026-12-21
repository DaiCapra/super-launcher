using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Super.Launcher;

// A video control: LibVLC decodes into a buffer, the control copies the newest frame into a bitmap and draws it. There is
// no native child window, so popups and overlays work over it, on every system.
//
// Threads: the UI thread only sets flags and queues commands. Every call into LibVLC (play, pause, seek, stop, dispose) runs
// on a pool thread, one at a time, and the stop never runs on the UI thread or on a thread LibVLC calls from. Each opened
// file is a Session with its own player and buffers, so a file picked quickly after another can't touch the first's frames,
// and a session's buffers are dropped only after its player has stopped.
internal sealed partial class VideoPlayer : Control
{
    private readonly List<Task> _releasing = [];
    private Session? _session;
    private bool _muted = true;

    // Raised on the UI thread when the first frame of a file shows and its length is known. The player is paused there
    // unless Play was called before.
    public event EventHandler? Opened;

    // Raised on the UI thread at the end of the file. Play starts it again.
    public event EventHandler? Ended;

    // Raised on the UI thread with a reason when the file can't be played, or the library isn't there.
    public event EventHandler<string>? Failed;

    public bool IsOpen => _session is not null;

    public bool IsPlaying => _session?.IsPlaying == true;

    public TimeSpan Duration => _session is { Length: > 0 } session ? TimeSpan.FromMilliseconds(session.Length) : TimeSpan.Zero;

    // VLC 3 reports its time a few times a second, so between its reports the position is worked out while it plays.
    public TimeSpan Position => _session?.Position ?? TimeSpan.Zero;

    // Frames shown since the file was opened.
    public long FramesDisplayed => _session?.Frames ?? 0;

    public bool IsMuted
    {
        get => _muted;
        set
        {
            _muted = value;
            _session?.SetMuted(value);
        }
    }

    // Loads the file and shows its first frame, paused. Any file before it is released first.
    public void Open(string path)
    {
        Detach();
        var session = new Session(this, path, _muted);
        _session = session;
        session.Start();
    }

    public void Play() => _session?.Play();

    public void Pause() => _session?.Pause();

    // Pauses and goes back to the start, still showing the first frame (a real stop would blank the video).
    public void Stop() => _session?.Stop();

    // Only the newest position is sought, and a new seek waits until the last one has shown a frame: the recordings have a
    // keyframe only every 8 s or so, a precise seek decodes from there, and asking faster than that would restart it
    // before it showed anything. With final the position is sought at once, as the end of a drag does.
    public void Seek(TimeSpan position, bool final = false) => _session?.Seek((long)position.TotalMilliseconds, final);

    // Lets go of the file, and completes when it is released: the recording script can then overwrite it.
    public Task UnloadAsync()
    {
        Detach();
        lock (_releasing)
        {
            return Task.WhenAll(_releasing.ToArray());
        }
    }

    // A cheap fingerprint of the frame on show, so a test can see that a seek changed the picture. Zero without one.
    public long FrameHash() => _session?.FrameHash() ?? 0;

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        if (_session?.Bitmap is { } bitmap)
        {
            double scale = Math.Min(Bounds.Width / bitmap.Size.Width, Bounds.Height / bitmap.Size.Height);
            var size = new Size(bitmap.Size.Width * scale, bitmap.Size.Height * scale);
            var target = new Rect((Bounds.Width - size.Width) / 2, (Bounds.Height - size.Height) / 2, size.Width, size.Height);
            context.DrawImage(bitmap, new Rect(bitmap.Size), target);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // The window is closing, or the page left the tree: nothing may keep playing, or hold the file.
        Detach();
        base.OnDetachedFromVisualTree(e);
    }

    // Lets the session go on a pool thread, and keeps track of it until it has stopped.
    private void Detach()
    {
        if (_session is not { } session)
        {
            return;
        }

        _session = null;
        session.Bitmap?.Dispose();
        session.Bitmap = null;
        var release = Task.Run(session.Release);
        lock (_releasing)
        {
            _releasing.Add(release);
        }

        release.ContinueWith(done =>
        {
            lock (_releasing)
            {
                _releasing.Remove(done);
            }
        }, TaskScheduler.Default);
        InvalidateVisual();
    }
}
