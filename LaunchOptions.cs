using System.IO;
using System.Text.Json;

namespace Super.Launcher;

// What the command line asks for: the game's folder, the flags, and why it can't start, if it can't.
public sealed record LaunchOptions(bool Background, string? Command, string? Root, RepoPaths? Paths, string? Error)
{
    public const string BackgroundFlag = "--background";
    public const string SendFlag = "--send";

    public static LaunchOptions Parse(string[] arguments, string currentDirectory)
    {
        // --background is for tests that drive the launcher: see MainWindow.
        bool background = arguments.Contains(BackgroundFlag);
        string[] args = [.. arguments.Where(arg => arg != BackgroundFlag)];

        // --send <command> hands the command to the launcher already open on the repo, and opens no window.
        int send = Array.IndexOf(args, SendFlag);
        string? command = send < 0 ? null : string.Join(' ', args[(send + 1)..]);
        if (send >= 0)
        {
            args = args[..send];
        }

        // The game's repo is the first argument, or the first folder up from the current one that holds launcher.json.
        string? root = args.Length > 0 ? RootFromArgument(args[0]) : RepoPaths.FindRoot(currentDirectory);
        if (root is null)
        {
            return new LaunchOptions(background, command, null, null,
                $"Pass the game's folder as an argument, or start the launcher inside it. The folder must hold a {GameProfile.FileName}.");
        }

        if (command is not null)
        {
            return new LaunchOptions(background, command, root, null, null);
        }

        try
        {
            return new LaunchOptions(background, null, root, new RepoPaths(root, GameProfile.Load(root)), null);
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            return new LaunchOptions(background, null, root, null, exception.Message);
        }
    }

    private static string? RootFromArgument(string argument)
    {
        string path = Path.GetFullPath(argument);
        if (File.Exists(path))
        {
            path = Path.GetDirectoryName(path)!;
        }

        return File.Exists(Path.Combine(path, GameProfile.FileName)) ? path : null;
    }
}
