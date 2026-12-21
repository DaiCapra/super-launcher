using System.IO;

namespace Super.Launcher;

// Where the Record button saves a video, from the Recorder tab's settings.
public static class RecorderOutput
{
    public const string DefaultName = "{date}_{time}";

    // Windows' set on every system, so a video can be moved between them.
    private const string InvalidCharacters = "\"<>|:*?\\/";

    public static readonly int[] FrameRates = [24, 30, 60];

    // The heights a video can be scaled to. 0 keeps the size of the game's window.
    public static readonly int[] Heights = [0, 2160, 1440, 1080, 720, 480];

    public static string HeightName(int height) => height == 0 ? "Window size" : $"{height}p";

    // The saved height if the tab offers it, else the window's.
    public static int Height(int saved) => Array.IndexOf(Heights, saved) >= 0 ? saved : 0;

    // The folder typed, from the repo's root when relative, or the game's own when none is typed.
    public static string Folder(string typed, string root, string gameFolder) =>
        typed.Trim() is { Length: > 0 } folder ? Path.GetFullPath(Path.Combine(root, folder)) : gameFolder;

    // The name with {date}, {time} and {game} filled in and anything a file name can't hold replaced. Empty gives the default.
    public static string Name(string pattern, string game, DateTime now)
    {
        string name = (pattern.Trim() is { Length: > 0 } typed ? typed : DefaultName)
            .Replace("{date}", now.ToString("yyyy-MM-dd"), StringComparison.OrdinalIgnoreCase)
            .Replace("{time}", now.ToString("HH-mm-ss"), StringComparison.OrdinalIgnoreCase)
            .Replace("{game}", game, StringComparison.OrdinalIgnoreCase);
        if (name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        name = string.Concat(name.Select(letter => letter < ' ' || InvalidCharacters.Contains(letter) ? '-' : letter)).Trim(' ', '.');
        return name.Length > 0 ? name : "recording";
    }

    // The video's path: the first of name.mp4, name-2.mp4, ... that isn't taken, so a recording never replaces another.
    public static string File(string folder, string name, Func<string, bool> exists)
    {
        string path = Path.Combine(folder, name + ".mp4");
        for (int number = 2; exists(path); number++)
        {
            path = Path.Combine(folder, $"{name}-{number}.mp4");
        }

        return path;
    }

    // The nearest rate the tab offers.
    public static int FrameRate(int saved) => FrameRates.MinBy(rate => Math.Abs(rate - saved));
}
