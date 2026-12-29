using System.IO;

namespace Super.Launcher;

// The steps for one Play: build steps, the full build to fall back on if a fast build fails, and the game.
public sealed class LaunchPlan
{
    public required string Summary { get; init; }
    public required IReadOnlyList<Command> Build { get; init; }
    public required IReadOnlyList<Command> Fallback { get; init; }
    public required Command Game { get; init; }
    public required string Stamp { get; init; }
    public required string StampFile { get; init; }

    public const string CrashDiagnosticLayer = "VK_LAYER_LUNARG_crash_diagnostic";

    // Super builds every shader for the browser as well where naga is installed. A desktop game never reads those.
    private const string WebShadersProperty = "SuperWebShaders";

    // Keeps MSBuild running between builds, so the next one starts warm.
    private const string BuildServerVariable = "DOTNET_CLI_USE_MSBUILD_SERVER";

    public static LaunchPlan Create(LaunchSettings settings, RepoPaths paths, LaunchState state, bool restarting = false) =>
        settings.Watches ? ForWatch(settings, paths, state, restarting) : ForRun(settings, paths, state);

    private static LaunchPlan ForRun(LaunchSettings settings, RepoPaths paths, LaunchState state)
    {
        string configuration = settings.Configuration;
        Command[] full =
        [
            Dotnet(paths, "Full build", BuildArguments(paths.GameFolder, configuration), writesStamp: true,
                sourceStamps: FullBuildStamps(state.Sources, paths.GameStampFile(configuration))),
        ];

        var game = new Command(
            "Game",
            paths.GameExe(configuration),
            GameArguments.For(settings, paths.Root, paths.Profile),
            GameEnvironment(settings, paths),
            paths.Root,
            Raised: true);

        string? reason = paths.Profile.FastBuild
            ? FullBuildReason(settings.ForceFullBuild, state.SavedBuildStamp, state.Stamp, state.MissingContent)
            : "fast build is off";
        IReadOnlyList<Command> build = reason is null ? FastBuild(paths, configuration, state.Sources) : full;
        return new LaunchPlan
        {
            Summary = $"{configuration}: " + (reason is not null ? $"full build ({reason})" : build.Count == 0 ? "up to date" : "fast build"),
            Build = build,
            Fallback = reason is null ? full : [],
            Game = game,
            Stamp = state.Stamp,
            StampFile = paths.BuildStampFile(configuration),
        };
    }

    // A project whose files are as they were at its last build is left alone. The game's stamp holds the libraries',
    // so a changed library builds the game too. One MSBuild run builds them all in order, each without its references
    // and on one node: a run for each would start MSBuild again and read again the projects they share.
    private static List<Command> FastBuild(RepoPaths paths, string configuration, SourceState? sources)
    {
        var names = new List<string>();
        var builds = new List<(string Project, string Task)>();
        var stamps = new Dictionary<string, string>();
        string[] projects = paths.Profile.Libraries;
        foreach (var (i, project) in projects.Index())
        {
            var library = sources?.Libraries[i];
            if (library is { Unchanged: true })
            {
                continue;
            }

            names.Add(projects.Length == 1 ? "library" : Path.GetFileNameWithoutExtension(project));
            builds.Add((project, BuildTask(paths.FromRoot(project), null)));
            if (library is not null)
            {
                stamps[library.StampFile] = library.Now;
            }
        }

        if (sources is not { GameUnchanged: true })
        {
            names.Add("game");
            builds.Add((paths.Profile.GameProject, BuildTask(paths.FromRoot(paths.Profile.GameProject), paths.Profile.SkipCookProperty)));
            if (sources is not null)
            {
                stamps[paths.GameStampFile(configuration)] = sources.Game;
            }
        }

        if (builds.Count == 0)
        {
            return [];
        }

        string file = paths.FastBuildProject(configuration);
        var tasks = builds.Index().SelectMany(build => new[]
        {
            BuildProgress.Task(build.Index + 1, builds.Count, Path.GetFileNameWithoutExtension(build.Item.Project)),
            build.Item.Task,
        });
        string text = string.Join("\n", ["<Project>", "  <Target Name=\"Build\">", .. tasks, "  </Target>", "</Project>", ""]);
        string[] arguments =
        [
            "msbuild", file, $"-p:Configuration={configuration}", "-p:BuildProjectReferences=false", $"-p:{WebShadersProperty}=false",
            "-m:1", "-nologo", "-v:m", .. paths.ArtifactsPath is { } artifacts ? [$"-p:ArtifactsPath={artifacts}"] : Array.Empty<string>(),
        ];
        return
        [
            new Command("Build " + List(names), "dotnet", arguments, BuildEnvironment(), paths.Root, Quiet: true,
                SourceStamps: sources is null ? null : stamps, Files: new Dictionary<string, string> { [file] = text }),
        ];
    }

    // The line of a fast build's project that builds one project, with the property that skips its cook, if it has one.
    private static string BuildTask(string project, string? skipCook)
    {
        string properties = skipCook is null ? "" : $" Properties=\"{skipCook}=true\"";
        return $"    <MSBuild Projects=\"{System.Security.SecurityElement.Escape(project)}\" Targets=\"Build\"{properties} />";
    }

    // "a", "a and b" or "a, b and c".
    private static string List(List<string> names) =>
        names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

    // dotnet watch builds the whole graph itself, since hot reload needs it. Only restore and the cook are skipped.
    private static LaunchPlan ForWatch(LaunchSettings settings, RepoPaths paths, LaunchState state, bool restarting)
    {
        var environment = GameEnvironment(settings, paths);
        environment["DOTNET_WATCH_SUPPRESS_EMOJIS"] = "1";
        // dotnet watch builds too, and MSBuild reads environment variables as properties.
        environment[WebShadersProperty] = "false";
        if ((state.ContentCooked || restarting) && paths.Profile.SkipCookProperty is { } property)
        {
            environment[property] = "true";
        }

        string[] watch =
        [
            "watch", "--project", paths.GameFolder, "--non-interactive", "--no-restore", .. ArtifactsSwitch(paths), "--",
            .. GameArguments.For(settings, paths.Root, paths.Profile),
        ];

        string? reason = FullBuildReason(settings.ForceFullBuild, state.SavedRestoreStamp, state.Stamp, missingContent: null);
        var build = new List<Command>();
        if (reason is not null)
        {
            build.Add(Dotnet(paths, "Restore", ["restore", paths.GameFolder, "-nologo", "-v:q"], writesStamp: true));
        }

        if (restarting)
        {
            // Watch owns its next startup, but the current game stays open until this build has succeeded.
            string[] skipCook = state.ContentCooked && !settings.ForceFullBuild ? SkipCook(paths) : [];
            build.Add(Dotnet(paths, "Build game for hot reload", [.. BuildArguments(paths.GameFolder, settings.Configuration, "--no-restore"), .. skipCook]));
        }

        return new LaunchPlan
        {
            Summary = reason is null ? "hot reload" : $"hot reload: restore ({reason})",
            Build = build,
            Fallback = [],
            Game = new Command("dotnet watch", "dotnet", watch, environment, paths.Root),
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

    private static Dictionary<string, string?> GameEnvironment(LaunchSettings settings, RepoPaths paths)
    {
        // Tells the game the launcher restarts it on request (see RestartRequest).
        var environment = new Dictionary<string, string?>
        {
            [paths.Restart.EnvironmentVariable] = "1",
            [paths.Restart.SourceVariable] = paths.Root,
        };
        if (paths.Profile.GameSoundToggle)
        {
            environment["SUPER_LAUNCHER_MUTE_FILE"] = paths.GameMuteFile;
        }

        if (paths.GameRecordFolder is not null)
        {
            environment["SUPER_LAUNCHER_RECORD_FILE"] = paths.GameRecordFile;
        }

        if (settings.TieredJit)
        {
            // Starts the game about half a second sooner. Super turns it off so a seed always draws the same picture.
            environment["DOTNET_TieredCompilation"] = "1";
        }

        if (settings.GpuCrashDumps)
        {
            // The Vulkan SDK's Crash Diagnostic Layer. When the GPU is lost it writes what each queue was running.
            environment["VK_INSTANCE_LAYERS"] = CrashDiagnosticLayer;
            environment["CDL_OUTPUT_PATH"] = Path.Combine(paths.Logs, "gpu");
            environment["CDL_DUMP_SHADERS"] = "on_crash";
        }

        return environment;
    }

    // Minimal verbosity, not quiet: it names each project as it is built (see BuildProgress).
    private static string[] BuildArguments(string folder, string configuration, params string[] switches) =>
        ["build", folder, "-c", configuration, .. switches, $"-p:{WebShadersProperty}=false", "-nologo", "-v:m"];

    // The MSBuild switch for a fast build, if the game has a cook step to skip.
    private static string[] SkipCook(RepoPaths paths) =>
        paths.Profile.SkipCookProperty is { } property ? [$"-p:{property}=true"] : [];

    private static string[] ArtifactsSwitch(RepoPaths paths) =>
        paths.ArtifactsPath is { } artifacts ? ["--artifacts-path", artifacts] : [];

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
        var libraries = new List<LibrarySource>();
        var earlier = new List<string>();
        string[] excluded = paths.SourceExcludes;
        foreach (var (project, folder) in paths.Profile.Libraries.Zip(paths.LibraryFolders))
        {
            // A library's stamp holds the ones before it, so a changed library also builds the libraries after it.
            string stampFile = paths.LibraryStampFile(project, configuration);
            string now = BuildStamp.Sources(paths.Root, [folder], excluded, [.. earlier]);
            libraries.Add(new LibrarySource(folder, stampFile, now, BuildStamp.Read(stampFile)));
            earlier.Add($"library|{now}");
        }

        string game = BuildStamp.Sources(paths.Root, [paths.GameFolder, .. paths.SourceFolders], excluded, [.. earlier]);
        return new SourceState(libraries, game, BuildStamp.Read(paths.GameStampFile(configuration)));
    }

    internal static Command Dotnet(RepoPaths paths, string label, string[] arguments, bool quiet = false, bool writesStamp = false,
        IReadOnlyDictionary<string, string>? sourceStamps = null) =>
        new(label, "dotnet", [.. arguments, .. ArtifactsSwitch(paths)], BuildEnvironment(), paths.Root, quiet, writesStamp, sourceStamps);

    internal static Dictionary<string, string?> BuildEnvironment() => new() { [BuildServerVariable] = "1" };
}
