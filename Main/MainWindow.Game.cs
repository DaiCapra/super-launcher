using System.Diagnostics;
using System.IO;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Super.Launcher;

// The Game tab: the game's window inside the launcher, the spinner while it loads, the title bar's Play/Stop switch and
// the mute and record switches.
public partial class MainWindow
{
    private const string BuildToolTip = "Build what changed, as Run would, without starting the game.";

    // Whether the game opens inside the Game tab. Only Windows can; elsewhere the box is ignored.
    private bool Embeds => LaunchForm.EmbedsGame && GameHost.IsSupported;

    // Whether a game builds, starts or runs.
    private bool Playing => _busy || _game is not null;

    private void FocusGameIfSelected()
    {
        if (GameTab.IsChecked == true)
        {
            GameHost.FocusGame();
        }
    }

    // Once the window has handled the click or activation, which moves the focus itself.
    private void FocusGameSoon() => Dispatcher.UIThread.InvokeAsync(FocusGameIfSelected, DispatcherPriority.Input);

    // Shows the Game tab's host while a game's window is in it, and hides it the moment the window goes, so the view
    // clears as soon as the game starts closing. Runs while a game does, and once more after it ends.
    private void ShowGameView()
    {
        _gameView.IsEnabled = _game is not null;
        bool shown = GameHost.HasGame;
        if (shown != GameHost.IsVisible)
        {
            GameHost.IsVisible = shown;
            if (shown)
            {
                if (_game is not null)
                {
                    _game.WindowShown = true;
                }
                GameHost.Fit();
                FocusGameIfSelected();
            }
            else
            {
                RestoreLauncherFocus();
            }
        }

        ShowGameSpinner();
    }

    // The embedded game has its own native keyboard focus. Return it to the launcher when that window goes away,
    // but do not steal focus if the user has switched to another application.
    private void RestoreLauncherFocus()
    {
        if (IsActive && GameTab.IsChecked == true)
        {
            GameHost.ReturnFocus();
            GameTab.Focus();
        }
    }

    private void OnGameMuteChanged()
    {
        bool muted = GameMuteButton.IsChecked == true;
        try
        {
            if (muted)
            {
                TextFile.Write(_paths.GameMuteFile, "");
            }
            else
            {
                File.Delete(_paths.GameMuteFile);
            }
        }
        catch (Exception exception) when (Failure.IsFile(exception))
        {
            GameMuteButton.IsChecked = File.Exists(_paths.GameMuteFile);
            _log.Add($"Couldn't change game sound: {exception.Message}", LogKind.Warning);
        }

        FocusGameSoon();
    }

    // With Play in launcher on, the game opens its window inside the Game tab's host, which must be on screen to have
    // a handle to give. Returns the command, with that handle when it is embedded.
    private async Task<(Command Command, bool Embedded)> EmbedAsync(Command command)
    {
        if (!Embeds)
        {
            return (command, false);
        }

        if (GameHost.Container == IntPtr.Zero)
        {
            GameTab.IsChecked = true;
            // The host makes its window once it is attached and laid out, which the layout pass after this does.
            var wait = Stopwatch.StartNew();
            while (GameHost.Container == IntPtr.Zero && wait.Elapsed < TimeSpan.FromSeconds(3))
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Loaded);
                if (GameHost.Container == IntPtr.Zero)
                {
                    await Task.Delay(10);
                }
            }
        }

        return GameHost.Container == IntPtr.Zero
            ? (command, false)
            : (command with { Arguments = [.. command.Arguments, "--parent-window", GameHost.Container.ToString()] }, true);
    }

    // The Game tab's spinner shows while a game it will hold is building or starting. dotnet watch starts a new game
    // after each rebuild, so while it runs a missing window means one is on its way. The native game window covers
    // Avalonia's content, so the spinner is shown only while the host is hidden, which it is while there is no game.
    private void ShowGameSpinner()
    {
        bool starting = _game is { } game && (game.Watches || !game.WindowShown);
        _spinner.Show(Embeds && (_busy || starting) && !GameHost.HasGame);
    }

    // The title bar's Play/Stop switch fills Play while a game builds, starts or runs, and Stop while none does. A
    // running game turns the footer's Play button into Stop, and a build its Build button.
    private void ShowGamePlaying()
    {
        bool playing = Playing;
        GamePlayButton.Tag = playing;
        GameStopButton.Tag = !playing;
        bool running = _game is not null && !_busy;
        string playTip = running ? "Stop the game (§)" : "Play (§)";
        PlayButton.Content = running ? "Stop" : "Play";
        ToolTip.SetTip(PlayButton, playTip);
        ToolTip.SetTip(GamePlayButton, playTip);
        BuildButton.Content = _busy ? "Stop" : "Build";
        ToolTip.SetTip(BuildButton, _busy ? "Stop the build or the start (§)" : BuildToolTip);
        BuildButton.IsEnabled = !_busy || _canStop;
        // A game that ends finishes its video by itself.
        GameRecordButton.IsEnabled = _game is not null;
        if (_game is null && _recording.Video is not null)
        {
            EndRecording();
        }
    }
}
