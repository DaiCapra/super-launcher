using System.Diagnostics;
using System.IO;

namespace Super.Launcher;

// The video the running game records of itself. A marker file names it: the game records for as long as the file is
// there, and finishes its video when the file goes.
internal sealed class GameRecording(RepoPaths paths)
{
    // The video being recorded, or null.
    public string? Video { get; private set; }

    // The game keeps this second file beside the marker for as long as it has a video open. A launcher that was killed
    // mid-recording leaves it behind.
    public string OpenFile => paths.GameRecordFile + ".open";

    // The game deletes the marker when its video ends by itself, as it does when the game's window changes size.
    public bool EndedByGame => Video is not null && !File.Exists(paths.GameRecordFile);

    // height is what the video is scaled to, 0 for the window's.
    public void Start(string video, int framesPerSecond, int height)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(video)!);
        TextFile.Write(paths.GameRecordFile, $"{video}\n{framesPerSecond}\n{height}");
        Video = video;
    }

    // Takes the marker away. Also with no recording on, to clear a marker left behind.
    public void End()
    {
        Video = null;
        try
        {
            File.Delete(paths.GameRecordFile);
        }
        catch (DirectoryNotFoundException)
        {
            // The folder is made by the first save: no folder, no marker.
        }
    }

    // Waits for a game that was told to stop recording to finish its video: killed before, it would leave a broken file.
    public async Task VideoSavedAsync(RunningProcess game)
    {
        var limit = Stopwatch.StartNew();
        while (File.Exists(OpenFile) && !game.HasExited && limit.Elapsed < TimeSpan.FromSeconds(15))
        {
            await Task.Delay(50);
        }
    }
}
