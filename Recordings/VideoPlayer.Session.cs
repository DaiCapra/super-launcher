using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using LibVLCSharp.Shared;

namespace Super.Launcher;

internal sealed partial class VideoPlayer
{
    // One opened file: the LibVLC player and the frame buffers that go with it.
    private sealed class Session
    {
        private readonly VideoPlayer _owner;
        private readonly string _path;
        private readonly object _sync = new();
        private readonly FrameBuffers _buffers = new();
        private readonly PlaybackClock _clock = new();
        private readonly ConcurrentQueue<Action<MediaPlayer>> _commands = new();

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

        private int _uploadPending;
        private int _firstFrame;
        private long _frameCount;

        private volatile bool _pauseOnFirstFrame = true;
        private volatile bool _wanted;
        private volatile bool _ended;
        private long _length = -1;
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
                double milliseconds = _clock.Milliseconds(IsPlaying);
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
            _clock.Set(Position.TotalMilliseconds);
            _wanted = true;
            _lastSought = -1;
            Enqueue(player =>
            {
                if (_ended)
                {
                    // A player that reached the end ignores Play: stop it and start again.
                    _ended = false;
                    _clock.Set(0);
                    player.Stop();
                }

                ApplyMute(player);
                player.Play();
            });
        }

        public void Pause()
        {
            _pauseOnFirstFrame = false;
            _clock.Set(Position.TotalMilliseconds);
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

            _clock.Set(milliseconds);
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
            _buffers.Release();
        }

        public long FrameHash() => _buffers.Hash();

        private async Task StartAsync()
        {
            try
            {
                var library = await VideoLibrary.LoadAsync().ConfigureAwait(false);
                if (library is null)
                {
                    PostIfCurrent(owner => owner.Failed?.Invoke(owner, $"{VideoLibrary.InstallHint} ({VideoLibrary.Error})"));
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
                            _clock.Set(e.Time);
                        }
                    };
                    player.EndReached += (_, _) =>
                    {
                        _ended = true;
                        PostIfCurrent(owner => owner.Ended?.Invoke(owner, EventArgs.Empty));
                    };
                    player.EncounteredError += (_, _) => PostIfCurrent(owner => owner.Failed?.Invoke(owner, "LibVLC could not play this file."));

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
                PostIfCurrent(owner => owner.Failed?.Invoke(owner, $"{e.GetType().Name}: {e.Message}"));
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

        // On the UI thread, if the player still shows this session.
        private void PostIfCurrent(Action<VideoPlayer> action) => Dispatcher.UIThread.Post(() =>
        {
            if (_owner._session == this)
            {
                action(_owner);
            }
        });

        // LibVLC's video thread, from here to OnDisplay.
        private uint OnFormat(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
        {
            // BGRA, as the bitmap has it.
            Marshal.WriteInt32(chroma, 'R' | ('V' << 8) | ('3' << 16) | ('2' << 24));
            pitches = (uint)_buffers.Format((int)width, (int)height);
            lines = height;
            return 1;
        }

        private IntPtr OnLock(IntPtr opaque, IntPtr planes)
        {
            Marshal.WriteIntPtr(planes, _buffers.BackAddress);
            return IntPtr.Zero;
        }

        private void OnDisplay(IntPtr opaque, IntPtr picture)
        {
            if (!_buffers.Swap())
            {
                return;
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

                    PostIfCurrent(owner => owner.Opened?.Invoke(owner, EventArgs.Empty));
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

            if (_buffers.CopyTo(Bitmap) is not { } bitmap)
            {
                return;
            }

            Bitmap = bitmap;
            _owner.InvalidateVisual();
        }
    }
}
