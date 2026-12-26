using System.Diagnostics;
using Avalonia.Headless.XUnit;

namespace Super.Launcher.Tests;

// The Record button against a game that speaks the marker protocol: the marker names the video while it records, the
// game keeps a ".open" file while the video is unfinished, and the launcher waits for that before it kills the game.
public sealed class RecorderFlowTests
{
    // Records while the marker exists. Finishing the video takes a second and a half, then it writes "finished".
    private const string Program = """
        string marker = Environment.GetEnvironmentVariable("SUPER_LAUNCHER_RECORD_FILE")!;
        string open = marker + ".open";
        string finished = marker + ".finished";
        bool recording = false;
        while (true)
        {
            if (!recording && File.Exists(marker))
            {
                recording = true;
                File.WriteAllText(open, "x");
                Console.WriteLine("recording");
            }
            else if (recording && !File.Exists(marker))
            {
                Thread.Sleep(1500);
                File.WriteAllText(finished, DateTime.Now.Ticks.ToString());
                File.Delete(open);
                recording = false;
                Console.WriteLine("finished");
            }
            Thread.Sleep(20);
        }
        """;

    [AvaloniaFact]
    public async Task TheMarkerFollowsTheRecordButtonAndStopWaitsForTheVideo()
    {
        Assert.SkipUnless(Platform.OnPath("ffmpeg"), "Recording needs ffmpeg on the PATH.");
        using var game = new BuildableGame("LauncherRec", """, "gameRecordFolder": "clips" """, Program);
        var window = game.OpenWindow();
        string marker = game.Paths.GameRecordFile;

        window.PlayButton.Press();
        await Wait.ForAsync(() => window.StatusText.Text == "Game running", 90000, "the game to run");
        Assert.True(window.GameRecordButton.IsEnabled);
        Assert.False(File.Exists(marker));

        // Record: the marker names the video, its frame rate and its height, and the game opens its video.
        window.GameRecordButton.Press(true);
        Assert.True(File.Exists(marker));
        string[] lines = File.ReadAllLines(marker);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith(Path.Combine(game.Paths.Root, "clips"), lines[0], StringComparison.OrdinalIgnoreCase);
        await Wait.ForAsync(() => File.Exists(marker + ".open"), 10000, "the game's .open marker");

        // The button off takes the marker away at once, while the game is still finishing its video.
        window.GameRecordButton.Press(false);
        Assert.False(File.Exists(marker));
        await Wait.ForAsync(() => File.Exists(marker + ".finished"), 10000, "the video to finish");
        await Wait.ForAsync(() => !File.Exists(marker + ".open"), 10000, "the game's .open marker to go");
        File.Delete(marker + ".finished");

        // Stop in the middle of a recording: the launcher waits for the video before it kills the game.
        window.GameRecordButton.Press(true);
        await Wait.ForAsync(() => File.Exists(marker + ".open"), 10000, "the game's .open marker");
        var clock = Stopwatch.StartNew();
        var lines2 = new List<string>();
        await window.RunCommandAsync("stop", lines2.Add);
        Assert.True(clock.Elapsed >= TimeSpan.FromSeconds(1), $"Stop returned after {clock.Elapsed}: it didn't wait for the video");
        Assert.True(File.Exists(marker + ".finished"), "The game was killed before it finished its video");
        Assert.False(File.Exists(marker));
        Assert.False(window.GameRecordButton.IsChecked);
        window.Close();
    }
}
