using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Super.Launcher;

// The video and its controls: play, stop, sound, the seek bar and the clock.
internal sealed partial class RecordingsView
{
    // Plays the video here, muted and looping. The same unchanged file is left playing.
    private void ShowVideo(string file)
    {
        var stamp = File.GetLastWriteTimeUtc(file);
        if (file == _loadedVideo && stamp == _loadedStamp)
        {
            return;
        }

        if (file == _failedVideo && stamp == _failedStamp)
        {
            // It didn't play the last time and nothing changed: the hint says why.
            return;
        }

        _loadedVideo = file;
        _loadedStamp = stamp;
        _failedVideo = null;
        _hint.IsVisible = false;
        _video.Open(file);
        _video.Play();
        _clockTimer.Start();
        ShowPlaying(true, stopped: false);
    }

    // The first frame is up and the length known: the controls come alive.
    private void OnVideoOpened()
    {
        // A shorter video clamps the slider's old value, which must not count as a seek.
        WriteSeek(() =>
        {
            _seek.Value = 0;
            _seek.Maximum = _video.Duration > TimeSpan.Zero ? Math.Max(0.1, _video.Duration.TotalSeconds) : 1;
        });
        _video.Opacity = 1;
        _hint.IsVisible = false;
        _play.IsEnabled = _stop.IsEnabled = _sound.IsEnabled = _seek.IsEnabled = true;
    }

    // The player or the library says the file can't be played here: say why. Open still hands it to the system's player.
    private void OnVideoFailed(string reason)
    {
        _failedVideo = _loadedVideo;
        _failedStamp = _loadedStamp;
        StopVideo();
        Hint($"The video can't be played here: {reason}\nOpen plays it with the program the system picks.");
    }

    // The play button plays, and while the video plays it is the pause button.
    private void TogglePlay()
    {
        if (_playing)
        {
            _video.Pause();
            ShowPlaying(false, stopped: false);
        }
        else
        {
            PlayVideo();
        }
    }

    private void PlayVideo()
    {
        _video.Play();
        ShowPlaying(true, stopped: false);
    }

    // Stops where a player would: paused on the first frame.
    private void StopPlayback()
    {
        _video.Stop();
        ShowPlaying(false, stopped: true);
        Tick();
    }

    // The switch's filled side: Play (as Pause) while playing, Stop when stopped, neither when paused in the middle.
    private void ShowPlaying(bool playing, bool stopped)
    {
        _playing = playing;
        _play.Tag = playing;
        _stop.Tag = stopped;
        _play.Content = this.ThemeGeometry(playing ? "PauseIcon" : "PlayIcon");
        ToolTip.SetTip(_play, playing ? "Pause the video (Space)" : "Play the video (Space)");
    }

    // The sound button, as the title bar's: the volume icon when it is on, the muted one in the accent. The video starts muted.
    private void ShowSound()
    {
        _sound.Content = this.ThemeGeometry(_video.IsMuted ? "MuteIcon" : "VolumeIcon");
        if (_video.IsMuted)
        {
            _sound.Foreground = this.ThemeBrush("AccentBrush");
        }
        else
        {
            _sound.ClearValue(TemplatedControl.ForegroundProperty);
        }

        ToolTip.SetTip(_sound, _video.IsMuted ? "Unmute the video" : "Mute the video");
    }

    // Lets go of the file, which the recording script needs to overwrite.
    private void StopVideo() => _ = StopVideoAsync();

    // The same, and completes when the player has let go.
    private Task StopVideoAsync()
    {
        _clockTimer.Stop();
        var unloaded = _video.UnloadAsync();
        _video.Opacity = 0;
        _loadedVideo = null;
        _play.IsEnabled = _stop.IsEnabled = _sound.IsEnabled = _seek.IsEnabled = false;
        ShowPlaying(false, stopped: false);
        _seeking = false;
        WriteSeek(() => _seek.Value = 0);
        _clock.Text = "";
        return unloaded;
    }

    // The video follows the slider as it is clicked or dragged, holding still until the button is let go.
    private void HookSeek()
    {
        _seek.ValueChanged += (_, _) =>
        {
            if (!_writingSeek)
            {
                // A drag changes the value faster than the player can seek; it works on the newest only.
                _video.Seek(TimeSpan.FromSeconds(_seek.Value));
                ShowClock(TimeSpan.FromSeconds(_seek.Value));
            }
        };

        // A press on the bar, on the thumb or beside it, starts a seek: the video holds still until it is let go.
        _seek.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(_seek).Properties.IsLeftButtonPressed && !_seeking)
            {
                _seeking = true;
                _resumeAfterSeek = _playing;
                _video.Pause();
                ShowPlaying(false, stopped: false);
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        _seek.AddHandler(InputElement.PointerReleasedEvent, (_, _) => EndSeek(), Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        _seek.PointerCaptureLost += (_, _) => EndSeek();
    }

    // The button is up: one last seek to where the drag stopped, then back to playing if it was.
    private void EndSeek()
    {
        if (!_seeking)
        {
            return;
        }

        _seeking = false;
        _video.Seek(TimeSpan.FromSeconds(_seek.Value), final: true);
        if (_resumeAfterSeek)
        {
            PlayVideo();
        }
    }

    // Moves the slider without seeking.
    private void WriteSeek(Action write)
    {
        _writingSeek = true;
        write();
        _writingSeek = false;
    }

    private void Tick()
    {
        if (_video.Duration <= TimeSpan.Zero || _seeking)
        {
            return;
        }

        var position = _video.Position;
        WriteSeek(() => _seek.Value = Math.Min(_seek.Maximum, position.TotalSeconds));
        ShowClock(position);
    }

    private void ShowClock(TimeSpan position)
    {
        if (_video.Duration > TimeSpan.Zero)
        {
            _clock.Text = $"{Clock(position)} / {Clock(_video.Duration)}";
        }
    }

    private static string Clock(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";
}
