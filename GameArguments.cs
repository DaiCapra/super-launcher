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

        if (!string.IsNullOrWhiteSpace(settings.Seed))
        {
            arguments.Add("--seed");
            arguments.Add(settings.Seed.Trim());
        }

        if (!string.IsNullOrWhiteSpace(settings.Graphics))
        {
            arguments.Add("--graphics");
            var profile = settings.Graphics.Trim();
            arguments.Add(repoRoot != null && profile.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFullPath(profile, repoRoot)
                : profile);
        }

        if (!string.IsNullOrWhiteSpace(settings.DebugChannels))
        {
            arguments.Add("--debug");
            arguments.Add(settings.DebugChannels.Trim());
        }

        if (game?.Configuration(settings.ConfigurationName) is { } configuration)
        {
            arguments.AddRange(configuration.Arguments);
        }

        arguments.AddRange(Split(settings.ExtraArgs));
        return arguments;
    }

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
