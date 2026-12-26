using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Super.Launcher;

// A video with its controls: play, stop, sound, the seek bar and the clock. Without a video it shows a hint.
internal sealed class VideoPane : Grid
{
    private readonly VideoPlayer _player = new() { Opacity = 0, IsHitTestVisible = false };
    private readonly TextBlock _problem = new() { TextWrapping = TextWrapping.Wrap, Padding = new Thickness(10, 6), Background = Super.Launcher.Theme.Frozen(Color.FromArgb(190, 10, 10, 12)), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom, IsVisible = false };
    private readonly TextBlock _hint = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 440, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _play = new() { Focusable = false };
    private readonly Button _stop = new() { Focusable = false };
    private readonly Button _sound = new() { Width = 36, Height = 28, Padding = new Thickness(0), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Focusable = false };
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
    private readonly TextBlock _clock = new() { VerticalAlignment = VerticalAlignment.Center, Width = 92, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 0, 12, 0) };
    private readonly DispatcherTimer _clockTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };

    // The file in the player and the last one that didn't play, each with the time it was written.
    private (string File, DateTime Written)? _loaded;
    private (string File, DateTime Written)? _failed;
    private bool _playing;
    private bool _seeking;
    private bool _resumeAfterSeek;
    private bool _writingSeek;

    public VideoPane()
    {
        RowDefinitions.Add(new RowDefinition(GridLength.Star));
        RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Children.Add(BuildStage());
        var transport = BuildTransport();
        SetRow(transport, 1);
        Children.Add(transport);

        EnableControls(false);
        ShowPlaying(false, stopped: false);
        ShowSound();
        _play.Click += (_, _) => TogglePlay();
        _stop.Click += (_, _) => Stop();
        _sound.Click += (_, _) =>
        {
            _player.IsMuted = !_player.IsMuted;
            ShowSound();
        };
        _player.Opened += (_, _) => OnOpened();
        // The video loops.
        _player.Ended += (_, _) => Play();
        _player.Failed += (_, reason) => OnFailed(reason);
        HookSeek();
        _clockTimer.Tick += (_, _) => Tick();
    }

    // The button at the end of the controls that hands the video to the system's player. The page says what it does.
    public Button OpenButton { get; } = new() { Content = "Open", Padding = new Thickness(12, 4) };

    // For tests.
    internal VideoPlayer Player => _player;

    internal Slider SeekBar => _seek;

    internal string ClockText => _clock.Text ?? "";

    internal string HintText => _hint.IsVisible ? _hint.Text ?? "" : "";

    // Plays the video here, muted and looping. The same unchanged file is left playing.
    public void Show(string file)
    {
        var video = (file, File.GetLastWriteTimeUtc(file));
        // A file that didn't play the last time and hasn't changed isn't tried again: the hint says why.
        if (video == _loaded || video == _failed)
        {
            return;
        }

        _loaded = video;
        _failed = null;
        _hint.IsVisible = false;
        _player.Open(file);
        _clockTimer.Start();
        Play();
    }

    // Plays the video from where it is, or from the start if another one is loaded.
    public void Play(string file)
    {
        if (file == _loaded?.File)
        {
            Play();
        }
        else
        {
            Show(file);
        }
    }

    // Shows the text in place of a video, and lets go of the one that was there.
    public void ShowHint(string text)
    {
        _ = UnloadAsync();
        _hint.Text = text;
        _hint.IsVisible = true;
    }

    // What went wrong with the recording, in a bar at the bottom. Empty hides it.
    public void ShowProblem(string text)
    {
        _problem.Text = text;
        _problem.IsVisible = text != "";
    }

    // Lets go of the file, which the recording script needs to overwrite. Completes when the player has let go.
    public Task UnloadAsync()
    {
        _clockTimer.Stop();
        var unloaded = _player.UnloadAsync();
        _player.Opacity = 0;
        _loaded = null;
        EnableControls(false);
        ShowPlaying(false, stopped: false);
        _seeking = false;
        WriteSeek(() => _seek.Value = 0);
        _clock.Text = "";
        return unloaded;
    }

    // The window is closing: wait a moment for the player to stop, so the file is free when the launcher exits.
    public void Close()
    {
        _clockTimer.Stop();
        _player.UnloadAsync().Wait(TimeSpan.FromSeconds(2));
    }

    // Space plays and pauses, Left and Right step through the video. Only while it shows and nothing else wants the key:
    // text boxes and buttons keep theirs, and the tree keeps its arrows on a kind or group, which has no video.
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (!_seek.IsEnabled || !IsVisible || focused is TextBox)
        {
            return false;
        }

        if (key == Key.Space && modifiers == KeyModifiers.None && focused is not Button)
        {
            TogglePlay();
            return true;
        }

        if (key is not (Key.Left or Key.Right) || modifiers is not (KeyModifiers.None or KeyModifiers.Shift))
        {
            return false;
        }

        // The game records at 30 frames a second. A frame step pauses, or playback would run straight past it.
        bool frame = modifiers == KeyModifiers.Shift;
        if (frame)
        {
            Pause();
        }
        else if (!_playing)
        {
            ShowPlaying(false, stopped: false);
        }

        double step = frame ? 1.0 / 30 : 1;
        _seek.Value += key == Key.Left ? -step : step;
        return true;
    }

    // The video, black behind it so a short clip doesn't float on the panel; the hint covers it when there's none.
    private Border BuildStage()
    {
        _hint.Foreground = this.ThemeBrush("SecondaryTextBrush");
        _problem.Foreground = this.ThemeBrush("ErrorBrush");
        return new Border
        {
            Background = Super.Launcher.Theme.Frozen(Color.FromRgb(10, 10, 12)),
            Child = new Grid { Children = { _player, _hint, _problem } },
        };
    }

    private DockPanel BuildTransport()
    {
        // The same Play and Stop switch as the title bar's: the filled side is where the video is.
        _play.Classes.Add("PlaySegment");
        _stop.Classes.Add("StopSegment");
        _stop.Content = this.ThemeGeometry("StopIcon");
        ToolTip.SetTip(_stop, "Stop and go back to the start");
        var switchBox = new Border
        {
            Padding = new Thickness(1), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1),
            Background = this.ThemeBrush("TrackBrush"), BorderBrush = this.ThemeBrush("FieldBorderBrush"),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _play, _stop } },
        };
        _sound.Classes.Add("IconButton");
        _seek.Classes.Add("SeekSlider");
        ToolTip.SetTip(_seek, "Left and Right step 1 s, with Shift one frame");
        ToolTip.SetTip(OpenButton, "Open the video with the program the system picks");
        _clock.Foreground = this.ThemeBrush("SecondaryTextBrush");

        DockPanel.SetDock(switchBox, Dock.Left);
        DockPanel.SetDock(_sound, Dock.Left);
        DockPanel.SetDock(OpenButton, Dock.Right);
        DockPanel.SetDock(_clock, Dock.Right);
        return new DockPanel { Margin = new Thickness(8, 4), Children = { switchBox, _sound, OpenButton, _clock, _seek } };
    }

    private void EnableControls(bool enabled) =>
        _play.IsEnabled = _stop.IsEnabled = _sound.IsEnabled = _seek.IsEnabled = enabled;

    // The first frame is up and the length known: the controls come alive.
    private void OnOpened()
    {
        // A shorter video clamps the slider's old value, which must not count as a seek.
        WriteSeek(() =>
        {
            _seek.Value = 0;
            _seek.Maximum = _player.Duration > TimeSpan.Zero ? Math.Max(0.1, _player.Duration.TotalSeconds) : 1;
        });
        _player.Opacity = 1;
        _hint.IsVisible = false;
        EnableControls(true);
    }

    // The player or the library says the file can't be played here: say why. Open still hands it to the system's player.
    private void OnFailed(string reason)
    {
        _failed = _loaded;
        ShowHint($"The video can't be played here: {reason}\nOpen plays it with the program the system picks.");
    }

    // The play button plays, and while the video plays it is the pause button.
    private void TogglePlay()
    {
        if (_playing)
        {
            Pause();
        }
        else
        {
            Play();
        }
    }

    private void Play()
    {
        _player.Play();
        ShowPlaying(true, stopped: false);
    }

    private void Pause()
    {
        _player.Pause();
        ShowPlaying(false, stopped: false);
    }

    // Stops where a player would: paused on the first frame.
    private void Stop()
    {
        _player.Stop();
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
        _sound.Content = this.ThemeGeometry(_player.IsMuted ? "MuteIcon" : "VolumeIcon");
        if (_player.IsMuted)
        {
            _sound.Foreground = this.ThemeBrush("AccentBrush");
        }
        else
        {
            _sound.ClearValue(TemplatedControl.ForegroundProperty);
        }

        ToolTip.SetTip(_sound, _player.IsMuted ? "Unmute the video" : "Mute the video");
    }

    // The video follows the slider as it is clicked or dragged, holding still until the button is let go.
    private void HookSeek()
    {
        _seek.ValueChanged += (_, _) =>
        {
            if (!_writingSeek)
            {
                // A drag changes the value faster than the player can seek; it works on the newest only.
                _player.Seek(TimeSpan.FromSeconds(_seek.Value));
                ShowClock(TimeSpan.FromSeconds(_seek.Value));
            }
        };

        // A press on the bar, on the thumb or beside it, starts a seek: the video holds still until it is let go.
        _seek.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(_seek).Properties.IsLeftButtonPressed && !_seeking)
            {
                _seeking = true;
                _resumeAfterSeek = _playing;
                Pause();
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        _seek.AddHandler(PointerReleasedEvent, (_, _) => EndSeek(), RoutingStrategies.Bubble, handledEventsToo: true);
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
        _player.Seek(TimeSpan.FromSeconds(_seek.Value), final: true);
        if (_resumeAfterSeek)
        {
            Play();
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
        if (_player.Duration <= TimeSpan.Zero || _seeking)
        {
            return;
        }

        var position = _player.Position;
        WriteSeek(() => _seek.Value = Math.Min(_seek.Maximum, position.TotalSeconds));
        ShowClock(position);
    }

    private void ShowClock(TimeSpan position)
    {
        if (_player.Duration > TimeSpan.Zero)
        {
            _clock.Text = $"{Clock(position)} / {Clock(_player.Duration)}";
        }
    }

    private static string Clock(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";
}
