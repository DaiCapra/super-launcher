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
