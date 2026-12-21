using System.IO;
using System.Text;

namespace Super.Launcher;

// The command line the game gets from the launcher's settings.
public static class GameArguments
{
    public static List<string> For(LaunchSettings settings, string? repoRoot = null, GameProfile? game = null)
    {
        var arguments = new List<string>();
        bool loadRestart = settings.LoadOverride ?? settings.Mode == LaunchMode.LoadSave;
        if (loadRestart)
        {
            arguments.Add("--load");
        }
        else if (game?.Starts is { } starts)
        {
            // A restart into a new world (LoadOverride false) is a quick start, whatever start is picked.
            var kind = settings.LoadOverride == false ? StartKind.QuickStart : settings.Start;
            arguments.AddRange(starts.Arguments(kind) ?? []);
        }

        arguments.AddRange(Option("--seed", settings.Seed));
        arguments.AddRange(Option("--graphics", GraphicsProfile(settings.Graphics.Trim(), repoRoot)));
        arguments.AddRange(Option("--debug", settings.DebugChannels));

        if (game?.Configuration(settings.ConfigurationName) is { } configuration)
        {
            arguments.AddRange(configuration.Arguments);
        }

        if (game?.Renderer(settings.Renderer) is { } renderer)
        {
            arguments.AddRange(renderer.Arguments);
        }

        foreach (var item in game?.Switches ?? [])
        {
            if (settings.Switches.Contains(item.Name))
            {
                arguments.AddRange(item.Arguments);
            }
        }

        arguments.AddRange(Split(settings.ExtraArgs));
        return arguments;
    }

    // The flag and the trimmed value, or nothing for a blank value.
    private static string[] Option(string flag, string value) => string.IsNullOrWhiteSpace(value) ? [] : [flag, value.Trim()];

    // A graphics profile given as a JSON file is a path from the repo's root.
    private static string GraphicsProfile(string profile, string? repoRoot) =>
        repoRoot != null && profile.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? Path.GetFullPath(profile, repoRoot) : profile;

    // Splits on spaces, keeping "quoted parts" together.
    public static List<string> Split(string text)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        bool quoted = false;
        bool any = false;
        foreach (char c in text)
        {
            if (c == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any)
                {
                    parts.Add(current.ToString());
                    current.Clear();
                    any = false;
                }
            }
            else
            {
                current.Append(c);
                any = true;
            }
        }

        if (any)
        {
            parts.Add(current.ToString());
        }

        return parts;
    }
}
