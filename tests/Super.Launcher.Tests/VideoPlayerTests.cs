using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Super.Launcher.Tests;

// The video control with a real LibVLC, on a small clip; and the page without one. They skip on a machine without LibVLC
// (a Linux without vlc), where the fallback tests are the ones that count.
public sealed class VideoPlayerTests
{
    [AvaloniaFact]
    public void OpensOnTheFirstFramePlaysSeeksAndUnloads()
    {
        RequireLibrary();
        using var folder = new Scratch();
        string clip = folder.Clip("a.mp4");
        var (window, player) = HostPlayer();
        int opened = 0;
        player.Opened += (_, _) => opened++;

        player.Open(clip);
        RecordingsTests.WaitFor(() => opened == 1, what: "the first frame");
        Assert.InRange(player.Duration.TotalSeconds, 1.7, 2.3);
        Assert.False(player.IsPlaying);
        long first = player.FrameHash();
        Assert.NotEqual(0, first);
        WindowShots.Save(window, "video-first-frame");

        player.Play();
        RecordingsTests.WaitFor(() => player.Position > TimeSpan.FromSeconds(0.4), what: "playing");
        Assert.True(player.IsPlaying);
        player.Pause();
        Assert.False(player.IsPlaying);
        var paused = player.Position;
        Thread.Sleep(300);
        Assert.Equal(paused, player.Position);

        player.Seek(TimeSpan.FromSeconds(1.5));
        Assert.InRange(player.Position.TotalSeconds, 1.49, 1.51);
        RecordingsTests.WaitFor(() => player.FrameHash() != first, what: "a frame at the new place");
        Thread.Sleep(700);
        Dispatcher.UIThread.RunJobs();
        WindowShots.Save(window, "video-after-seek");

        player.Stop();
        Assert.Equal(TimeSpan.Zero, player.Position);

        Unload(player);
        Assert.False(player.IsOpen);
        File.Copy(folder.Clip("b.mp4"), clip, overwrite: true);
        window.Close();
    }

    [AvaloniaFact]
    public void ADragSeeksTheNewestPositionWithoutBlockingTheUi()
    {
        RequireLibrary();
        using var folder = new Scratch();
        var (window, player) = HostPlayer();
        bool opened = false;
        player.Opened += (_, _) => opened = true;
        player.Open(folder.Clip("a.mp4"));
        RecordingsTests.WaitFor(() => opened, what: "the first frame");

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

        RecordingsTests.WaitFor(() => player.FrameHash() != first, what: "a frame at the new place");
        Thread.Sleep(600);
        Dispatcher.UIThread.RunJobs();
        long settled = player.FrameHash();
        Thread.Sleep(400);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(settled, player.FrameHash());
        Assert.InRange(player.Position.TotalSeconds, 1.49, 1.51);
        Unload(player);
        window.Close();
    }

    [AvaloniaFact]
    public void PlaysAgainAfterTheEnd()
    {
        RequireLibrary();
        using var folder = new Scratch();
        var (window, player) = HostPlayer();
        int ended = 0;
        player.Ended += (_, _) => ended++;
        player.Open(folder.Clip("a.mp4"));
        player.Play();
        RecordingsTests.WaitFor(() => ended == 1, what: "the end");
        Assert.False(player.IsPlaying);

        long frames = player.FramesDisplayed;
        player.Play();
        RecordingsTests.WaitFor(() => player.IsPlaying && player.Position < TimeSpan.FromSeconds(1) && player.FramesDisplayed > frames, what: "playing again");
        RecordingsTests.WaitFor(() => ended == 2, what: "the second end");
        Unload(player);
        window.Close();
    }

    [AvaloniaFact]
    public void FilesPickedQuicklyOneAfterAnotherEndOnTheLastAndAreAllReleased()
    {
        RequireLibrary();
        using var folder = new Scratch();
        var files = new[] { "a.mp4", "b.mp4", "c.mp4", "d.mp4" }.Select(folder.Clip).ToList();
        var (window, player) = HostPlayer();
        int opened = 0;
        player.Opened += (_, _) => opened++;

        foreach (string file in files)
        {
            player.Open(file);
        }

        RecordingsTests.WaitFor(() => opened >= 1, what: "the last file");
        Thread.Sleep(300);
        Dispatcher.UIThread.RunJobs();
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
        RequireLibrary();
        using var folder = new Scratch();
        string clip = folder.Clip("a.mp4");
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

        Thread.Sleep(300);
        Dispatcher.UIThread.RunJobs();
        Assert.False(opened);
        Assert.False(player.IsOpen);
        File.Copy(folder.Clip("b.mp4"), clip, overwrite: true);
        window.Close();
    }

    [AvaloniaFact]
    public void ClosingTheWindowWhilePlayingLetsGoOfTheFile()
    {
        RequireLibrary();
        using var folder = new Scratch();
        string clip = folder.Clip("a.mp4");
        var (window, player) = HostPlayer();
        player.Open(clip);
        player.Play();
        RecordingsTests.WaitFor(() => player.FramesDisplayed > 3, what: "frames");

        window.Close();

        string other = folder.Clip("b.mp4");
        RecordingsTests.WaitFor(() =>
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
        using var folder = new Scratch();
        var (window, player) = HostPlayer();
        var reasons = new List<string>();
        player.Failed += (_, reason) => reasons.Add(reason);
        VideoLibrary.ForcedError = "DllNotFoundException: libvlc";
        try
        {
            player.Open(folder.Clip("a.mp4"));
            RecordingsTests.WaitFor(() => reasons.Count == 1, what: "the failure");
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
        string video = TestClip.WriteTo(Path.Combine(game.Root, "out", "recordings", "tips", "fishing.mp4"));
        var (window, view) = RecordingsTests.Host(game);
        VideoLibrary.ForcedError = "DllNotFoundException: libvlc";
        try
        {
            view.ShowEntries([new RecordingEntry("fishing", "tip", "water", RecordingStatus.Passed, "", DateTimeOffset.Now, 2, "out/recordings/tips/fishing.mp4")]);
            var leaf = (TreeViewItem)((TreeViewItem)((TreeViewItem)view.Tree.Items[0]!).Items[0]!).Items[0]!;
            view.Tree.SelectedItem = leaf;
            RecordingsTests.WaitFor(() => view.HintText.Contains("can't be played here"), what: "the hint");

            Assert.Contains("DllNotFoundException: libvlc", view.HintText);
            Assert.Contains("Open plays it", view.HintText);
            var open = RecordingsTests.ButtonNamed(view, "Open");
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

        Assert.True(File.Exists(video));
        window.Close();
    }

    [AvaloniaFact]
    public void ThePagePlaysTheVideoAndTheSeekBarMovesTheClip()
    {
        RequireLibrary();
        using var game = new RecordingsGame();
        TestClip.WriteTo(Path.Combine(game.Root, "out", "recordings", "tips", "fishing.mp4"));
        var window = new MainWindow(game.Paths);
        WindowShots.ShowNormal(window, 1100, 680);
        window.RecordingsTab.IsVisible = true;
        window.RecordingsTab.IsChecked = true;
        var view = window.RecordingsView;
        view.Load(game.Paths, game.Profile);
        RecordingsTests.WaitFor(() => view.Listing.IsCompleted, what: "the list");
        view.ShowEntries([new RecordingEntry("fishing", "tip", "water", RecordingStatus.Passed, "", DateTimeOffset.Now, 2, "out/recordings/tips/fishing.mp4")]);
        view.Tree.SelectedItem = (TreeViewItem)((TreeViewItem)((TreeViewItem)view.Tree.Items[0]!).Items[0]!).Items[0]!;

        // The video starts on its own, muted, and the controls come alive.
        RecordingsTests.WaitFor(() => view.SeekBar.IsEnabled, what: "the controls");
        Assert.True(view.Player.IsMuted);
        Assert.InRange(view.SeekBar.Maximum, 1.7, 2.3);
        RecordingsTests.WaitFor(() => view.Player.Position > TimeSpan.FromSeconds(0.3), what: "playing");
        RecordingsTests.WaitFor(() => view.ClockText.StartsWith("0:00 / 0:02"), what: "the clock");
        WindowShots.Save(window, "recordings-video-playing");

        // A click on the bar moves the clip there and holds it while the button is down.
        var bar = view.SeekBar;
        var at = global::Avalonia.VisualExtensions.TranslatePoint(bar, new global::Avalonia.Point(bar.Bounds.Width * 0.75, bar.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        WindowShots.Settle();
        Assert.InRange(bar.Value, 1.2, 1.8);
        Assert.False(view.Player.IsPlaying, "the video holds still while the bar is held");
        Assert.InRange(view.Player.Position.TotalSeconds, 1.2, 1.8);

        // A drag to the start, then let go: it ends where the pointer was, and plays on.
        var start = global::Avalonia.VisualExtensions.TranslatePoint(bar, new global::Avalonia.Point(bar.Bounds.Width * 0.1, bar.Bounds.Height / 2), window)!.Value;
        window.MouseMove(start);
        window.MouseUp(start, MouseButton.Left);
        WindowShots.Settle();
        Assert.InRange(bar.Value, 0, 0.6);
        Assert.InRange(view.Player.Position.TotalSeconds, 0, 0.8);
        Assert.True(view.Player.IsPlaying, "it was playing before the press, so it plays on");

        window.Close();
    }

    [AvaloniaFact]
    public void SpaceAndADoubleClickControlThePlayback()
    {
        RequireLibrary();
        using var game = new RecordingsGame();
        TestClip.WriteTo(Path.Combine(game.Root, "out", "recordings", "tips", "fishing.mp4"));
        var (window, view) = RecordingsTests.Host(game);
        view.ShowEntries([new RecordingEntry("fishing", "tip", "water", RecordingStatus.Passed, "", DateTimeOffset.Now, 2, "out/recordings/tips/fishing.mp4")]);
        var leaf = (TreeViewItem)((TreeViewItem)((TreeViewItem)view.Tree.Items[0]!).Items[0]!).Items[0]!;
        view.Tree.SelectedItem = leaf;
        RecordingsTests.WaitFor(() => view.SeekBar.IsEnabled, what: "the controls");
        Assert.True(leaf.Focus());

        // Space pauses what plays, and plays what is paused; the keys act on the tree's row.
        Assert.True(view.Player.IsPlaying);
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        Assert.False(view.Player.IsPlaying);
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        Assert.True(view.Player.IsPlaying);

        // Left steps back a second, Shift+Left a frame, which pauses.
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        view.SeekBar.Value = 1.5;
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        Assert.InRange(view.SeekBar.Value, 0.49, 0.51);
        window.KeyPress(Key.Right, RawInputModifiers.Shift, PhysicalKey.ArrowRight, null);
        Assert.InRange(view.SeekBar.Value, 0.52, 0.54);
        Assert.False(view.Player.IsPlaying);

        // A double click on the row plays it.
        var at = global::Avalonia.VisualExtensions.TranslatePoint(leaf, new global::Avalonia.Point(60, 10), window)!.Value;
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
        var window = new Window { Content = player, Width = 360, Height = 220 };
        window.Show();
        WindowShots.Settle();
        return (window, player);
    }

    // Lets go of the file, pumping the UI thread meanwhile as the app does.
    private static void Unload(VideoPlayer player)
    {
        var unloaded = player.UnloadAsync();
        RecordingsTests.WaitFor(() => unloaded.IsCompleted, what: "the player to let go");
        Assert.True(unloaded.IsCompletedSuccessfully);
    }

    private static void RequireLibrary()
    {
        if (VideoLibrary.LoadAsync().GetAwaiter().GetResult() is null)
        {
            Assert.Skip($"No LibVLC on this machine: {VideoLibrary.Error}");
        }
    }

    // Files in a temporary folder.
    private sealed class Scratch : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "super-launcher-video-" + Guid.NewGuid());

        public string Clip(string name) => TestClip.WriteTo(Path.Combine(_folder, name));

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, recursive: true);
            }
            catch (IOException)
            {
                // A player may still be going down; the temp folder is cleaned up eventually.
            }
        }
    }
}
