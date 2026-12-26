using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;

namespace Super.Launcher.Tests;

// The video control with a real LibVLC, on a small clip; and the page without one. They skip on a machine without LibVLC
// (a Linux without vlc), where the fallback tests are the ones that count.
public sealed class VideoPlayerTests
{
    [AvaloniaFact]
    public void OpensOnTheFirstFramePlaysSeeksAndUnloads()
    {
        TestClip.RequireLibrary();
        using var folder = new TempFolder(mayLinger: true);
        string clip = Clip(folder, "a.mp4");
        var (window, player) = HostPlayer();
        int opened = 0;
        player.Opened += (_, _) => opened++;

        player.Open(clip);
        Wait.For(() => opened == 1, what: "the first frame");
        Assert.InRange(player.Duration.TotalSeconds, 1.7, 2.3);
        Assert.False(player.IsPlaying);
        long first = player.FrameHash();
        Assert.NotEqual(0, first);
        WindowShots.Save(window, "video-first-frame");

        player.Play();
        Wait.For(() => player.Position > TimeSpan.FromSeconds(0.4), what: "playing");
        Assert.True(player.IsPlaying);
        player.Pause();
        Assert.False(player.IsPlaying);
        var paused = player.Position;
        Thread.Sleep(300);
        Assert.Equal(paused, player.Position);

        player.Seek(TimeSpan.FromSeconds(1.5));
        Assert.InRange(player.Position.TotalSeconds, 1.49, 1.51);
        Wait.For(() => player.FrameHash() != first, what: "a frame at the new place");
        Rest(700);
        WindowShots.Save(window, "video-after-seek");

        player.Stop();
        Assert.Equal(TimeSpan.Zero, player.Position);

        Unload(player);
        Assert.False(player.IsOpen);
        File.Copy(Clip(folder, "b.mp4"), clip, overwrite: true);
        window.Close();
    }

    [AvaloniaFact]
    public void ADragSeeksTheNewestPositionWithoutBlockingTheUi()
    {
        TestClip.RequireLibrary();
        using var folder = new TempFolder(mayLinger: true);
        var (window, player) = HostPlayer();
        bool opened = false;
        player.Opened += (_, _) => opened = true;
        player.Open(Clip(folder, "a.mp4"));
        Wait.For(() => opened, what: "the first frame");

        long first = player.FrameHash();
        var clock = Stopwatch.StartNew();
        for (int i = 0; i <= 300; i++)
        {
            player.Seek(TimeSpan.FromMilliseconds(i * 5));
        }

        // Where the drag stops, the last position is sought at once.
        player.Seek(TimeSpan.FromSeconds(1.5), final: true);
        Assert.True(clock.ElapsedMilliseconds < 500, $"301 seeks took {clock.ElapsedMilliseconds} ms on the UI thread");
        Assert.InRange(player.Position.TotalSeconds, 1.49, 1.51);

        Wait.For(() => player.FrameHash() != first, what: "a frame at the new place");
        Rest(600);
        long settled = player.FrameHash();
        Rest(400);
        Assert.Equal(settled, player.FrameHash());
        Assert.InRange(player.Position.TotalSeconds, 1.49, 1.51);
        Unload(player);
        window.Close();
    }

    [AvaloniaFact]
    public void PlaysAgainAfterTheEnd()
    {
        TestClip.RequireLibrary();
        using var folder = new TempFolder(mayLinger: true);
        var (window, player) = HostPlayer();
        int ended = 0;
        player.Ended += (_, _) => ended++;
        player.Open(Clip(folder, "a.mp4"));
        player.Play();
        Wait.For(() => ended == 1, what: "the end");
        Assert.False(player.IsPlaying);

        long frames = player.FramesDisplayed;
        player.Play();
        Wait.For(() => player.IsPlaying && player.Position < TimeSpan.FromSeconds(1) && player.FramesDisplayed > frames, what: "playing again");
        Wait.For(() => ended == 2, what: "the second end");
        Unload(player);
        window.Close();
    }

    [AvaloniaFact]
    public void FilesPickedQuicklyOneAfterAnotherEndOnTheLastAndAreAllReleased()
    {
        TestClip.RequireLibrary();
        using var folder = new TempFolder(mayLinger: true);
        var files = new[] { "a.mp4", "b.mp4", "c.mp4", "d.mp4" }.Select(name => Clip(folder, name)).ToList();
        var (window, player) = HostPlayer();
        int opened = 0;
        player.Opened += (_, _) => opened++;

        foreach (string file in files)
        {
            player.Open(file);
        }

        Wait.For(() => opened >= 1, what: "the last file");
        Rest(300);
        Assert.Equal(1, opened);

        Unload(player);
        foreach (string file in files)
        {
            File.Copy(files[0] == file ? files[1] : files[0], file, overwrite: true);
        }

        window.Close();
    }

    [AvaloniaFact]
    public void UnloadingWhileOpeningLeavesNothingBehind()
    {
        TestClip.RequireLibrary();
        using var folder = new TempFolder(mayLinger: true);
        string clip = Clip(folder, "a.mp4");
        var (window, player) = HostPlayer();
        bool opened = false;
        player.Opened += (_, _) => opened = true;

        for (int i = 0; i < 5; i++)
        {
            player.Open(clip);
            if (i % 2 == 0)
            {
                Thread.Sleep(i * 20);
            }

            Unload(player);
        }

        Rest(300);
        Assert.False(opened);
        Assert.False(player.IsOpen);
        File.Copy(Clip(folder, "b.mp4"), clip, overwrite: true);
        window.Close();
    }

    [AvaloniaFact]
    public void ClosingTheWindowWhilePlayingLetsGoOfTheFile()
    {
        TestClip.RequireLibrary();
        using var folder = new TempFolder(mayLinger: true);
        string clip = Clip(folder, "a.mp4");
        var (window, player) = HostPlayer();
        player.Open(clip);
        player.Play();
        Wait.For(() => player.FramesDisplayed > 3, what: "frames");

        window.Close();

        string other = Clip(folder, "b.mp4");
        Wait.For(() =>
        {
            try
            {
                File.Copy(other, clip, overwrite: true);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }, what: "the file to be free");
    }

    [AvaloniaFact]
    public void WithoutALibraryTheFailureIsReported()
    {
        using var folder = new TempFolder(mayLinger: true);
        var (window, player) = HostPlayer();
        var reasons = new List<string>();
        player.Failed += (_, reason) => reasons.Add(reason);
        VideoLibrary.ForcedError = "DllNotFoundException: libvlc";
        try
        {
            player.Open(Clip(folder, "a.mp4"));
            Wait.For(() => reasons.Count == 1, what: "the failure");
            Assert.Contains("DllNotFoundException: libvlc", reasons[0]);
            Unload(player);
        }
        finally
        {
            VideoLibrary.ForcedError = null;
        }

        window.Close();
    }

    [Fact]
    public void TheHintNamesThePackageToInstallOnLinux()
    {
        Assert.Contains("vlc", VideoLibrary.InstallHintFor(HostOs.Linux));
        Assert.Contains("apt install vlc", VideoLibrary.InstallHintFor(HostOs.Linux));
        Assert.Contains("videolan.org", VideoLibrary.InstallHintFor(HostOs.MacOS));
    }

    [AvaloniaFact]
    public void ThePageFallsBackToOpenWhenTheLibraryIsMissing()
    {
        using var game = new RecordingsGame();
        var fishing = game.RecordedTip("fishing", "water");
        var (window, view) = RecordingsPage.Host(game);
        VideoLibrary.ForcedError = "DllNotFoundException: libvlc";
        try
        {
            view.ShowEntries([fishing]);
            var leaf = view.Leaf("fishing");
            view.Tree.SelectedItem = leaf;
            Wait.For(() => view.HintText.Contains("can't be played here"), what: "the hint");

            Assert.Contains("DllNotFoundException: libvlc", view.HintText);
            Assert.Contains("Open plays it", view.HintText);
            var open = view.WithText<Button>("Open");
            Assert.True(open.IsVisible);
            Assert.True(open.IsEnabled, "Open still plays the file in the system's player");
            Assert.False(view.SeekBar.IsEnabled);
            WindowShots.Save(window, "recordings-no-library");

            // Picking it again doesn't flicker the hint or try the library again for nothing.
            view.Tree.SelectedItem = leaf;
            Assert.Contains("can't be played here", view.HintText);
        }
        finally
        {
            VideoLibrary.ForcedError = null;
        }

        Assert.True(File.Exists(game.PathOf(fishing.Path!)));
        window.Close();
    }

    [AvaloniaFact]
    public void ThePagePlaysTheVideoAndTheSeekBarMovesTheClip()
    {
        TestClip.RequireLibrary();
        using var game = new RecordingsGame();
        var fishing = game.RecordedTip("fishing", "water");
        var (window, view) = RecordingsPage.OpenTab(game);
        view.ShowEntries([fishing]);
        view.Tree.SelectedItem = view.Leaf("fishing");

        // The video starts on its own, muted, and the controls come alive.
        Wait.For(() => view.SeekBar.IsEnabled, what: "the controls");
        Assert.True(view.Player.IsMuted);
        Assert.InRange(view.SeekBar.Maximum, 1.7, 2.3);
        Wait.For(() => view.Player.Position > TimeSpan.FromSeconds(0.3), what: "playing");
        Wait.For(() => view.ClockText.StartsWith("0:00 / 0:02"), what: "the clock");
        WindowShots.Save(window, "recordings-video-playing");

        // A click on the bar moves the clip there and holds it while the button is down.
        var bar = view.SeekBar;
        Point At(double part) => bar.TranslatePoint(new Point(bar.Bounds.Width * part, bar.Bounds.Height / 2), window)!.Value;
        window.MouseDown(At(0.75), MouseButton.Left);
        WindowShots.Settle();
        Assert.InRange(bar.Value, 1.2, 1.8);
        Assert.False(view.Player.IsPlaying, "the video holds still while the bar is held");
        Assert.InRange(view.Player.Position.TotalSeconds, 1.2, 1.8);

        // A drag to the start, then let go: it ends where the pointer was, and plays on.
        window.MouseMove(At(0.1));
        window.MouseUp(At(0.1), MouseButton.Left);
        WindowShots.Settle();
        Assert.InRange(bar.Value, 0, 0.6);
        Assert.InRange(view.Player.Position.TotalSeconds, 0, 0.8);
        Assert.True(view.Player.IsPlaying, "it was playing before the press, so it plays on");

        window.Close();
    }

    [AvaloniaFact]
    public void SpaceAndADoubleClickControlThePlayback()
    {
        TestClip.RequireLibrary();
        using var game = new RecordingsGame();
        var fishing = game.RecordedTip("fishing", "water");
        var (window, view) = RecordingsPage.Host(game);
        view.ShowEntries([fishing]);
        var leaf = view.Leaf("fishing");
        view.Tree.SelectedItem = leaf;
        Wait.For(() => view.SeekBar.IsEnabled, what: "the controls");
        Assert.True(leaf.Focus());

        // Space pauses what plays, and plays what is paused; the keys act on the tree's row.
        Assert.True(view.Player.IsPlaying);
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Assert.False(view.Player.IsPlaying);
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Assert.True(view.Player.IsPlaying);

        // Left steps back a second, Shift+Left a frame, which pauses.
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        view.SeekBar.Value = 1.5;
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        Assert.InRange(view.SeekBar.Value, 0.49, 0.51);
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        Assert.InRange(view.SeekBar.Value, 0.52, 0.54);
        Assert.False(view.Player.IsPlaying);

        // A double click on the row plays it.
        var at = leaf.TranslatePoint(new Point(60, 10), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        WindowShots.Settle();
        Assert.True(view.Player.IsPlaying, "a double click plays the picked recording");
        window.Close();
    }

    // The player alone in a window.
    private static (Window Window, VideoPlayer Player) HostPlayer()
    {
        var player = new VideoPlayer { Width = 320, Height = 180 };
        return (Ui.Show(player, 360, 220), player);
    }

    // Lets go of the file, pumping the UI thread meanwhile as the app does.
    private static void Unload(VideoPlayer player)
    {
        var unloaded = player.UnloadAsync();
        Wait.For(() => unloaded.IsCompleted, what: "the player to let go");
        Assert.True(unloaded.IsCompletedSuccessfully);
    }

    private static string Clip(TempFolder folder, string name) => TestClip.WriteTo(folder.PathOf(name));

    // Lets the player work for a moment, and what it asks of the UI thread run.
    private static void Rest(int milliseconds)
    {
        Thread.Sleep(milliseconds);
        Dispatcher.UIThread.RunJobs();
    }
}
