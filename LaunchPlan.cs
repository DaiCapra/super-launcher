using System.IO;

namespace Super.Launcher;

// One process to run. Quiet hides its output (a fast build whose errors a full build shows again).
// WritesStamp: when it succeeds, the plan's stamp is written to the plan's stamp file.
// SourceStamps: files to write when it succeeds, with their text (the sources stamps of what it built).
public sealed record Command(
    string Label,
    string FileName,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,
    string WorkingDirectory,
    bool Quiet = false,
    bool WritesStamp = false,
    IReadOnlyDictionary<string, string>? SourceStamps = null)
{
    public override string ToString() => $"{FileName} {string.Join(' ', Arguments)}";
}

// What the folder looks like now: the stamp of Super and the project files, the stamps saved by the last full build and
// restore, and what's missing for content to count as cooked for the build's configuration (null when nothing is).
public sealed record LaunchState(
    string Stamp,
    string SavedBuildStamp,
    string SavedRestoreStamp,
    string? MissingContent,
    SourceState? Sources = null)
{
    public bool ContentCooked => MissingContent is null;
}

// A library's folder, the file its sources stamp is saved to, its stamp now and the one saved by its last build.
public sealed record LibrarySource(string Folder, string StampFile, string Now, string Saved)
{
    public bool Unchanged => Saved != "" && Saved == Now;
}

// The sources stamps of the libraries and the game now, and the ones saved by their last build. "" when there is none.
public sealed record SourceState(IReadOnlyList<LibrarySource> Libraries, string Game, string SavedGame)
{
    public bool GameUnchanged => SavedGame != "" && SavedGame == Game;
}

// The steps for one Play: build steps, the full build to fall back on if a fast build fails, and the game.
public sealed class LaunchPlan
{
    public required string Summary { get; init; }
    public required IReadOnlyList<Command> Build { get; init; }
    public required IReadOnlyList<Command> Fallback { get; init; }
    public required Command Game { get; init; }
    public required string Stamp { get; init; }
    public required string StampFile { get; init; }

    public static LaunchPlan Create(LaunchSettings settings, RepoPaths paths, LaunchState state, bool restarting = false)
    {
        return settings.Watches ? ForWatch(settings, paths, state, restarting) : ForRun(settings, paths, state);
    }

    private static LaunchPlan ForRun(LaunchSettings settings, RepoPaths paths, LaunchState state)
    {
        string configuration = settings.Configuration;
        string gameFile = paths.SourcesStampFile("game", configuration);
        var sources = state.Sources;
        var full = new[]
        {
            Dotnet(paths, "Full build", ["build", paths.GameFolder, "-c", configuration, "-nologo", "-v:q"], writesStamp: true) with
            {
                SourceStamps = FullBuildStamps(sources, gameFile),
            },
        };

        var game = new Command(
            "Game",
            paths.GameExe(configuration),
            GameArguments.For(settings, paths.Root, paths.Profile),
            GameEnvironment(settings, paths, skipCook: false),
            paths.Root);

        string? reason = paths.Profile.FastBuild
            ? FullBuildReason(settings.ForceFullBuild, state.SavedBuildStamp, state.Stamp, state.MissingContent)
            : "fast build is off";
        if (reason is not null)
        {
            return new LaunchPlan
            {
                Summary = $"{configuration}: full build ({reason})",
                Build = full,
                Fallback = [],
                Game = game,
                Stamp = state.Stamp,
                StampFile = paths.BuildStampFile(configuration),
            };
        }

        // A project whose files are as they were at its last build is left alone. The game's stamp holds the libraries',
        // so a changed library builds the game too.
        var build = new List<Command>();
        string[] projects = paths.Profile.Libraries;
        string[] folders = paths.LibraryFolders;
        for (int i = 0; i < projects.Length; i++)
        {
            var library = sources?.Libraries[i];
            if (library is { Unchanged: true })
            {
                continue;
            }

            string label = projects.Length == 1 ? "Build library" : $"Build {Path.GetFileNameWithoutExtension(projects[i])}";
            build.Add(Dotnet(paths, label, ["build", folders[i], "-c", configuration, "--no-restore", "--no-dependencies", "-nologo", "-v:q"], quiet: true) with
            {
                SourceStamps = library is null ? null : new Dictionary<string, string> { [library.StampFile] = library.Now },
            });
        }

        if (sources is not { GameUnchanged: true })
        {
            build.Add(Dotnet(paths, "Build game", ["build", paths.GameFolder, "-c", configuration, "--no-restore", "--no-dependencies", "-nologo", "-v:q", .. SkipCook(paths)], quiet: true) with
            {
                SourceStamps = sources is null ? null : new Dictionary<string, string> { [gameFile] = sources.Game },
            });
        }

        return new LaunchPlan
        {
            Summary = build.Count == 0 ? $"{configuration}: up to date" : $"{configuration}: fast build",
            Build = build,
            Fallback = full,
            Game = game,
            Stamp = state.Stamp,
            StampFile = paths.BuildStampFile(configuration),
        };
    }

    // dotnet watch builds the whole graph itself, since hot reload needs it. Only restore and the cook are skipped.
    private static LaunchPlan ForWatch(LaunchSettings settings, RepoPaths paths, LaunchState state, bool restarting)
    {
        var watchArguments = new List<string> { "watch", "--project", paths.GameFolder, "--non-interactive", "--no-restore", "--" };
        if (paths.ArtifactsPath is { } artifacts)
        {
            watchArguments.InsertRange(watchArguments.Count - 1, ["--artifacts-path", artifacts]);
        }
        watchArguments.AddRange(GameArguments.For(settings, paths.Root, paths.Profile));

        var environment = GameEnvironment(settings, paths, skipCook: state.ContentCooked || restarting);
        environment["DOTNET_WATCH_SUPPRESS_EMOJIS"] = "1";
        var game = new Command("dotnet watch", "dotnet", watchArguments, environment, paths.Root);

        string? reason = FullBuildReason(settings.ForceFullBuild, state.SavedRestoreStamp, state.Stamp, missingContent: null);
        var build = new List<Command>();
        if (reason is not null)
        {
            build.Add(Dotnet(paths, "Restore", ["restore", paths.GameFolder, "-nologo", "-v:q"], writesStamp: true));
        }

        if (restarting)
        {
            // Watch owns its next startup, but the current game stays open until this build has succeeded.
            var arguments = new List<string> { "build", paths.GameFolder, "-c", settings.Configuration, "--no-restore", "-nologo", "-v:q" };
            if (state.ContentCooked && !settings.ForceFullBuild)
            {
                arguments.AddRange(SkipCook(paths));
            }
            build.Add(Dotnet(paths, "Build game for hot reload", [.. arguments]));
        }
        return new LaunchPlan
        {
            Summary = reason is null ? "hot reload" : $"hot reload: restore ({reason})",
            Build = build,
            Fallback = [],
            Game = game,
            Stamp = state.Stamp,
            StampFile = paths.RestoreStampFile,
        };
    }

    private static string? FullBuildReason(bool forced, string savedStamp, string stamp, string? missingContent)
    {
        if (forced)
        {
            return "asked for";
        }

        if (savedStamp == "")
        {
            return "first run";
        }

        if (savedStamp != stamp)
        {
            return "the engine or a project file changed";
        }

        return missingContent is null ? null : $"no cooked content: {missingContent}";
    }

    private static Dictionary<string, string?> GameEnvironment(LaunchSettings settings, RepoPaths paths, bool skipCook)
    {
        // Tells the game the launcher restarts it on request (see RestartRequest).
        var environment = new Dictionary<string, string?>
        {
            [paths.Restart.EnvironmentVariable] = "1",
            [paths.Restart.SourceVariable] = paths.Root,
        };
        if (settings.TieredJit)
        {
            // Starts the game about half a second sooner. Super turns it off so a seed always draws the same picture.
            environment["DOTNET_TieredCompilation"] = "1";
        }

        if (skipCook && paths.Profile.SkipCookProperty is { } property)
        {
            // MSBuild reads environment variables as properties.
            environment[property] = "true";
        }

        return environment;
    }

    // The MSBuild switch for a fast build, if the game has a cook step to skip.
    private static string[] SkipCook(RepoPaths paths) =>
        paths.Profile.SkipCookProperty is { } property ? [$"-p:{property}=true"] : [];

    // The sources stamps a full build writes when it succeeds: every library's and the game's. Null when there is no sources info.
    private static Dictionary<string, string>? FullBuildStamps(SourceState? sources, string gameFile)
    {
        if (sources is null)
        {
            return null;
        }

        var stamps = sources.Libraries.ToDictionary(library => library.StampFile, library => library.Now);
        stamps[gameFile] = sources.Game;
        return stamps;
    }

    public static SourceState Sources(RepoPaths paths, string configuration)
    {
        string[] projects = paths.Profile.Libraries;
        string[] folders = paths.LibraryFolders;
        var libraries = new List<LibrarySource>();
        var earlier = new List<string>();
        for (int i = 0; i < projects.Length; i++)
        {
            // A library's stamp holds the ones before it, so a changed library also builds the libraries after it.
            string stampFile = paths.LibraryStampFile(projects[i], configuration);
            string now = BuildStamp.Sources(paths.Root, [folders[i]], [.. earlier]);
            libraries.Add(new LibrarySource(folders[i], stampFile, now, BuildStamp.Read(stampFile)));
            earlier.Add($"library|{now}");
        }

        string game = BuildStamp.Sources(paths.Root, [paths.GameFolder, .. paths.SourceFolders], [.. earlier]);
        return new SourceState(libraries, game, BuildStamp.Read(paths.SourcesStampFile("game", configuration)));
    }

    internal static Command Dotnet(RepoPaths paths, string label, string[] arguments, bool quiet = false, bool writesStamp = false) =>
        new(label, "dotnet", paths.ArtifactsPath is { } artifacts ? [.. arguments, "--artifacts-path", artifacts] : arguments,
            new Dictionary<string, string?>(), paths.Root, quiet, writesStamp);
}
