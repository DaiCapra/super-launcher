using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using LibVLCSharp.Shared;

namespace Super.Launcher;

// The video library, loaded once and only when the first video is shown: loading it takes a moment the launcher's
// start-up doesn't need. It is Windows' and macOS's own package, or the system's vlc on Linux.
internal static class VideoLibrary
{
    private static readonly object Gate = new();
    private static Task<LibVLC?>? _loading;

    private static string? _error;

    // Why the library can't be used, once a load has failed. Null while it works or hasn't been tried.
    public static string? Error => ForcedError ?? _error;

    // Set by a test to act as a machine without LibVLC.
    public static string? ForcedError { get; set; }

    // What to do about a missing library, for the page's hint.
    public static string InstallHint => InstallHintFor(Platform.Current);

    public static string InstallHintFor(HostOs os) => os switch
    {
        HostOs.Linux => "Install VLC for video here: the vlc package (sudo apt install vlc), or libvlc where your system names it.",
        HostOs.MacOS => "Install VLC from videolan.org for video here.",
        _ => "The video library didn't load.",
    };

    // The library, loaded on a pool thread the first time, or null with Error set when it can't be.
    public static Task<LibVLC?> LoadAsync()
    {
        if (ForcedError is not null)
        {
            return Task.FromResult<LibVLC?>(null);
        }

        lock (Gate)
        {
            return _loading ??= Task.Run(Load);
        }
    }

    private static LibVLC? Load()
    {
        try
        {
            // Throws when the native library is missing or its plugins are unusable.
            Core.Initialize();
            var options = new List<string> { "--quiet", "--no-video-title-show", "--no-osd" };
            if (Platform.Current == HostOs.Linux)
            {
                options.Add("--no-xlib");
            }

            return new LibVLC([.. options]);
        }
        catch (Exception e)
        {
            _error = $"{e.GetType().Name}: {e.Message}";
            return null;
        }
    }
}

// A video control: LibVLC decodes into a buffer, the control copies the newest frame into a bitmap and draws it. There is
// no native child window, so popups and overlays work over it, on every system.
//
// Threads: the UI thread only sets flags and queues commands. Every call into LibVLC (play, pause, seek, stop, dispose) runs
// on a pool thread, one at a time, and the stop never runs on the UI thread or on a thread LibVLC calls from. Each opened
// file is a Session with its own player and buffers, so a file picked quickly after another can't touch the first's frames,
// and a session's buffers are dropped only after its player has stopped.
internal sealed class VideoPlayer : Control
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

    private void Redraw(Session session)
    {
        if (_session == session)
        {
            InvalidateVisual();
        }
    }

    private void RaiseOpened(Session session)
    {
        if (_session == session)
        {
            Opened?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RaiseEnded(Session session)
    {
        if (_session == session)
        {
            Ended?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RaiseFailed(Session session, string reason)
    {
        if (_session == session)
        {
            Failed?.Invoke(this, reason);
        }
    }

    // One opened file: the LibVLC player and the frame buffers that go with it.
    private sealed class Session
    {
        private readonly VideoPlayer _owner;
        private readonly string _path;
        private readonly object _sync = new();
        private readonly object _frames = new();
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action<MediaPlayer>> _commands = new();

        // What LibVLC calls back into stays in fields, so the delegates are never collected.
        private readonly MediaPlayer.LibVLCVideoFormatCb _formatCallback;
        private readonly MediaPlayer.LibVLCVideoCleanupCb _cleanupCallback;
        private readonly MediaPlayer.LibVLCVideoLockCb _lockCallback;
        private readonly MediaPlayer.LibVLCVideoUnlockCb _unlockCallback;
        private readonly MediaPlayer.LibVLCVideoDisplayCb _displayCallback;

        private MediaPlayer? _player;
        private Media? _media;
        private volatile bool _cancelled;
        private int _draining;
        private bool _muted;

        // Two buffers in pinned memory: LibVLC writes the back one and the UI reads the front one. They are dropped, never
        // freed by hand, and only after the player has stopped.
        private byte[]? _front;
        private byte[]? _back;
        private IntPtr _backAddress;
        private int _width;
        private int _height;
        private int _pitch;
        private int _uploadPending;
        private int _firstFrame;
        private long _frameCount;

        private volatile bool _pauseOnFirstFrame = true;
        private volatile bool _wanted;
        private volatile bool _ended;
        private long _length = -1;
        private double _baseMilliseconds;
        private long _baseStamp;
        private long _ignoreTimeUntil;
        private long _seekTarget = -1;
        private long _lastSought = -1;
        private long _framesAtSeek = -1;
        private long _seekIssuedAt;
        private int _seekNow;
        private int _seekPump;

        public Session(VideoPlayer owner, string path, bool muted)
        {
            _owner = owner;
            _path = path;
            _muted = muted;
            _formatCallback = OnFormat;
            _cleanupCallback = (ref IntPtr _) => { };
            _lockCallback = OnLock;
            _unlockCallback = (_, _, _) => { };
            _displayCallback = OnDisplay;
        }

        // Only the UI thread reads and sets this.
        public WriteableBitmap? Bitmap { get; set; }

        public long Frames => Interlocked.Read(ref _frameCount);

        public long Length => Interlocked.Read(ref _length);

        public bool IsPlaying => _wanted && !_ended;

        public TimeSpan Position
        {
            get
            {
                double milliseconds = Volatile.Read(ref _baseMilliseconds);
                if (IsPlaying)
                {
                    milliseconds += Stopwatch.GetElapsedTime(Interlocked.Read(ref _baseStamp)).TotalMilliseconds;
                }

                if (Length > 0)
                {
                    milliseconds = Math.Min(milliseconds, Length);
                }

                return TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
            }
        }

        // Waits for the library, then opens the file. The UI thread never waits.
        public void Start() => Task.Run(StartAsync);

        public void Play()
        {
            _pauseOnFirstFrame = false;
            SetBase(Position.TotalMilliseconds);
            _wanted = true;
            _lastSought = -1;
            Enqueue(player =>
            {
                if (_ended)
                {
                    // A player that reached the end ignores Play: stop it and start again.
                    _ended = false;
                    SetBase(0);
                    player.Stop();
                }

                ApplyMute(player);
                player.Play();
            });
        }

        public void Pause()
        {
            _pauseOnFirstFrame = false;
            SetBase(Position.TotalMilliseconds);
            _wanted = false;
            Enqueue(player => player.SetPause(true));
        }

        public void Stop()
        {
            _pauseOnFirstFrame = false;
            _wanted = false;
            _lastSought = -1;
            Enqueue(player => player.SetPause(true));
            Seek(0, final: true);
        }

        public void SetMuted(bool muted)
        {
            _muted = muted;
            Enqueue(ApplyMute);
        }

        public void Seek(long milliseconds, bool final)
        {
            if (final && milliseconds == _lastSought && Volatile.Read(ref _seekTarget) < 0)
            {
                // The drag ended where the last seek went.
                return;
            }

            SetBase(milliseconds);
            // The player's own time reports of the old place must not pull the clock back for a moment.
            Interlocked.Exchange(ref _ignoreTimeUntil, Stopwatch.GetTimestamp() + Stopwatch.Frequency / 2);
            Interlocked.Exchange(ref _seekTarget, milliseconds);
            if (final)
            {
                Volatile.Write(ref _seekNow, 1);
            }

            if (Interlocked.Exchange(ref _seekPump, 1) == 0)
            {
                Task.Run(PumpSeeks);
            }
        }

        // Stops and drops everything. Runs on a pool thread: Stop waits for the video thread to end, so no callback runs
        // after it, and only then are the buffers let go.
        public void Release()
        {
            MediaPlayer? player;
            Media? media;
            lock (_sync)
            {
                _cancelled = true;
                player = _player;
                media = _media;
                _player = null;
                _media = null;
            }

            try
            {
                player?.Stop();
            }
            catch (Exception e) when (e is VLCException or InvalidOperationException)
            {
                // It was already stopped.
            }

            player?.Dispose();
            media?.Dispose();
            lock (_frames)
            {
                _front = null;
                _back = null;
                _backAddress = IntPtr.Zero;
            }
        }

        public long FrameHash()
        {
            lock (_frames)
            {
                if (_front is not { } front)
                {
                    return 0;
                }

                long hash = 17;
                for (int y = 0; y < _height; y += 16)
                {
                    for (int x = 0; x < _width; x += 16)
                    {
                        hash = (hash * 31) + BitConverter.ToInt32(front, (y * _pitch) + (x * 4));
                    }
                }

                return hash;
            }
        }

        private async Task StartAsync()
        {
            try
            {
                var library = await VideoLibrary.LoadAsync().ConfigureAwait(false);
                if (library is null)
                {
                    Post(() => _owner.RaiseFailed(this, $"{VideoLibrary.InstallHint} ({VideoLibrary.Error})"));
                    return;
                }

                lock (_sync)
                {
                    if (_cancelled)
                    {
                        return;
                    }

                    var player = new MediaPlayer(library);
                    player.SetVideoFormatCallbacks(_formatCallback, _cleanupCallback);
                    player.SetVideoCallbacks(_lockCallback, _unlockCallback, _displayCallback);

                    // These run on LibVLC's event thread: they only note things and post. Nothing here calls back into it.
                    player.LengthChanged += (_, e) => Interlocked.Exchange(ref _length, e.Length);
                    player.TimeChanged += (_, e) =>
                    {
                        // A report from just before a pause can come after it, and would move the resting clock.
                        if (_wanted && Stopwatch.GetTimestamp() >= Interlocked.Read(ref _ignoreTimeUntil))
                        {
                            SetBase(e.Time);
                        }
                    };
                    player.EndReached += (_, _) =>
                    {
                        _ended = true;
                        Post(() => _owner.RaiseEnded(this));
                    };
                    player.EncounteredError += (_, _) => Post(() => _owner.RaiseFailed(this, "LibVLC could not play this file."));

                    var media = new Media(library, _path, FromType.FromPath);
                    player.Media = media;
                    _media = media;
                    _player = player;
                    ApplyMute(player);
                    player.Play();
                }

                Drain();
            }
            catch (Exception e)
            {
                Post(() => _owner.RaiseFailed(this, $"{e.GetType().Name}: {e.Message}"));
            }
        }

        // The commands run in the order they came, one at a time, on a pool thread.
        private void Enqueue(Action<MediaPlayer> command)
        {
            _commands.Enqueue(command);
            Drain();
        }

        private void Drain()
        {
            if (Interlocked.Exchange(ref _draining, 1) == 1)
            {
                return;
            }

            Task.Run(() =>
            {
                do
                {
                    lock (_sync)
                    {
                        // Before the player exists the commands wait; its start drains again.
                        while (_player is { } player && _commands.TryDequeue(out var command))
                        {
                            try
                            {
                                command(player);
                            }
                            catch (Exception e) when (e is VLCException or InvalidOperationException)
                            {
                                // The player is going away.
                            }
                        }
                    }

                    Volatile.Write(ref _draining, 0);
                }
                while (_player is not null && !_commands.IsEmpty && Interlocked.Exchange(ref _draining, 1) == 0);
            });
        }

        private void ApplyMute(MediaPlayer player)
        {
            // Silent while it only runs to get the first frame, or picking a video would give a blip of its sound.
            bool muted = _muted || _pauseOnFirstFrame;
            player.Mute = muted;
            // VLC 3 ignores Mute until its audio output exists, so the volume is zeroed too.
            player.Volume = muted ? 0 : 100;
        }

        // Hands the newest wanted position to the player, when the last seek has shown its frame (or a second has passed,
        // or the drag has ended). Positions asked meanwhile replace each other, so nothing queues up.
        private async Task PumpSeeks()
        {
            while (true)
            {
                while (!_cancelled && Volatile.Read(ref _seekTarget) >= 0)
                {
                    bool open = Volatile.Read(ref _seekNow) == 1
                        || Frames != _framesAtSeek
                        || Stopwatch.GetElapsedTime(_seekIssuedAt).TotalMilliseconds > 1000;
                    if (!open)
                    {
                        await Task.Delay(10).ConfigureAwait(false);
                        continue;
                    }

                    long target = Interlocked.Exchange(ref _seekTarget, -1);
                    Volatile.Write(ref _seekNow, 0);
                    if (target < 0)
                    {
                        break;
                    }

                    _framesAtSeek = Frames;
                    _seekIssuedAt = Stopwatch.GetTimestamp();
                    _lastSought = target;
                    Enqueue(player => SeekTo(player, target));
                }

                Volatile.Write(ref _seekPump, 0);
                if (_cancelled || Volatile.Read(ref _seekTarget) < 0 || Interlocked.Exchange(ref _seekPump, 1) == 1)
                {
                    return;
                }
            }
        }

        private void SeekTo(MediaPlayer player, long target)
        {
            if (_ended)
            {
                _ended = false;
                player.Stop();
                player.Play();
                player.SetPause(true);
            }

            player.Time = target;
            Interlocked.Exchange(ref _ignoreTimeUntil, Stopwatch.GetTimestamp() + (Stopwatch.Frequency / 5));
        }

        private void SetBase(double milliseconds)
        {
            Volatile.Write(ref _baseMilliseconds, milliseconds);
            Interlocked.Exchange(ref _baseStamp, Stopwatch.GetTimestamp());
        }

        private static void Post(Action action) => Dispatcher.UIThread.Post(action);

        // LibVLC's video thread, from here to OnDisplay.
        private uint OnFormat(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
        {
            // BGRA, as the bitmap has it.
            Marshal.WriteInt32(chroma, 'R' | ('V' << 8) | ('3' << 16) | ('2' << 24));
            int w = (int)width;
            int h = (int)height;
            int pitch = w * 4;
            pitches = (uint)pitch;
            lines = (uint)h;
            lock (_frames)
            {
                _width = w;
                _height = h;
                _pitch = pitch;
                _front = GC.AllocateArray<byte>(pitch * h, pinned: true);
                _back = GC.AllocateArray<byte>(pitch * h, pinned: true);
                _backAddress = Marshal.UnsafeAddrOfPinnedArrayElement(_back, 0);
            }

            return 1;
        }

        private IntPtr OnLock(IntPtr opaque, IntPtr planes)
        {
            // Only the video thread changes the back buffer, and the swap is on that thread too.
            Marshal.WriteIntPtr(planes, _backAddress);
            return IntPtr.Zero;
        }

        private void OnDisplay(IntPtr opaque, IntPtr picture)
        {
            lock (_frames)
            {
                if (_back is null || _front is null)
                {
                    return;
                }

                (_front, _back) = (_back, _front);
                _backAddress = Marshal.UnsafeAddrOfPinnedArrayElement(_back, 0);
            }

            Interlocked.Increment(ref _frameCount);
            if (Interlocked.Exchange(ref _firstFrame, 1) == 0)
            {
                // Not from inside a callback: the command runs on the pool.
                Enqueue(player =>
                {
                    if (_pauseOnFirstFrame)
                    {
                        _pauseOnFirstFrame = false;
                        player.SetPause(true);
                    }

                    if (Length <= 0)
                    {
                        Interlocked.Exchange(ref _length, player.Length);
                    }

                    Post(() => _owner.RaiseOpened(this));
                });
            }

            if (Interlocked.Exchange(ref _uploadPending, 1) == 0)
            {
                Dispatcher.UIThread.Post(Upload, DispatcherPriority.Render);
            }
        }

        // On the UI thread: the newest frame into the bitmap.
        private void Upload()
        {
            Interlocked.Exchange(ref _uploadPending, 0);
            if (_owner._session != this)
            {
                return;
            }

            lock (_frames)
            {
                if (_front is not { } front)
                {
                    return;
                }

                if (Bitmap is null || Bitmap.PixelSize.Width != _width || Bitmap.PixelSize.Height != _height)
                {
                    Bitmap?.Dispose();
                    Bitmap = new WriteableBitmap(new PixelSize(_width, _height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                }

                using var buffer = Bitmap.Lock();
                if (buffer.RowBytes == _pitch)
                {
                    Marshal.Copy(front, 0, buffer.Address, _pitch * _height);
                }
                else
                {
                    for (int y = 0; y < _height; y++)
                    {
                        Marshal.Copy(front, y * _pitch, buffer.Address + (y * buffer.RowBytes), Math.Min(_pitch, buffer.RowBytes));
                    }
                }
            }

            _owner.Redraw(this);
        }
    }
}
