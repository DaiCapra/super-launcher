using System.IO;

namespace Super.Launcher;

// Where things are in a game's repo, and in the Super checkout beside it.
public sealed record RepoPaths(string Root, GameProfile Profile, bool RestartSlot = false)
{
    public string? Super => Profile.EngineFolder == "" ? null : FromRoot(Profile.EngineFolder);
    public string GameFolder => ProjectFolder(Profile.GameProject);
    public string[] LibraryFolders => [.. Profile.Libraries.Select(ProjectFolder)];
    public string Logs => Path.Combine(Root, "logs");
    public string Dist => Path.Combine(Root, "dist");
    public string PublishFolder => Path.Combine(Dist, Profile.Name);

    // Build exe builds in a folder of its own: another build's restore in the shared obj folders, which knows nothing of
    // the runtime published for, would fail it.
    public string PublishArtifacts => Path.Combine(Root, "bin", "publish");
    public string PublishedExe => Path.Combine(PublishFolder, ExeFile);

    // The native build has a folder of its own, so the two can be compared.
    public string NativePublishFolder => PublishFolder + "-native";
    public string NativePublishedExe => Path.Combine(NativePublishFolder, ExeFile);
    public string SettingsFile => Path.Combine(SettingsFolder, "settings.json");
    public string GameMuteFile => Path.Combine(SettingsFolder, "game-muted");

    // Holds the path of the video the running game records, while it records (see GameProfile.GameRecordFolder).
    public string GameRecordFile => Path.Combine(SettingsFolder, "game-recording");

    public string? GameRecordFolder => Profile.GameRecordFolder is { Length: > 0 } folder ? FromRoot(folder) : null;

    public IEnumerable<string> SourceFolders => Profile.SourceFolders.Select(FromRoot);

    public string[] SourceExcludes => [.. Profile.SourceExcludes.Select(FromRoot)];

    public string[] ProjectFiles =>
        [.. (Profile.ProjectFiles ?? ["Directory.Build.props", Profile.GameProject, .. Profile.Libraries]).Select(FromRoot)];

    public string? ArtifactsPath => RestartSlot ? Path.Combine(GameFolder, "bin", "restart") : null;
    private string SettingsFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Super.Launcher", Profile.Name);
    private string StampFolder => ArtifactsPath ?? Path.Combine(GameFolder, "obj");
    public string ExeFile => Profile.ResolvedExeName + Platform.ExecutableSuffix;

    public string OutputFolder(string configuration) => ArtifactsPath is { } artifacts
        ? Path.Combine(artifacts, "bin", Profile.ResolvedExeName, configuration.ToLowerInvariant())
        : DefaultOutputFolder(configuration);

    // A copy of a build that a game runs from (see RunCopy). Two, so a restart can fill one while the game uses the other.
    public string RunFolder(string configuration, int copy) =>
        Path.Combine(GameFolder, "bin", $"run-{copy}", configuration, Profile.TargetFramework);

    // In the usual output folder even for the restart slot, so a restarted game finds the saves of the one before.
    public string SaveFolder(string configuration) => Path.Combine(DefaultOutputFolder(configuration), "saves");

    public string GameExe(string configuration) => Path.Combine(OutputFolder(configuration), ExeFile);

    // Why content doesn't count as cooked, such as "no Erdenstone.exe", or null when it does.
    public string? MissingContent(string configuration)
    {
        string exe = GameExe(configuration);
        if (!File.Exists(exe))
        {
            return $"no {Path.GetFileName(exe)}";
        }

        if (Profile.ContentMarker is { } marker && !File.Exists(Path.Combine(OutputFolder(configuration), marker)))
        {
            return $"no {marker}";
        }

        return null;
    }

    public string BuildStampFile(string configuration) =>
        Path.Combine(StampFolder, configuration == "Debug" ? "super.stamp" : $"super.{configuration}.stamp");

    // The sources stamp of a project's last fast or full build, such as obj/library.Debug.sources.
    public string SourcesStampFile(string project, string configuration) =>
        Path.Combine(StampFolder, $"{project}.{configuration}.sources");

    public string GameStampFile(string configuration) => SourcesStampFile("game", configuration);

    // A library's sources stamp: "library" for LibraryProject (as Trains has), else "library-<csproj name>".
    public string LibraryStampFile(string project, string configuration) => SourcesStampFile(
        project == Profile.LibraryProject ? "library" : "library-" + Path.GetFileNameWithoutExtension(project), configuration);

    // The project a fast build runs, which builds each changed project in order (see LaunchPlan).
    public string FastBuildProject(string configuration) => Path.Combine(StampFolder, $"fast-build.{configuration}.proj");

    public string RestoreStampFile => Path.Combine(StampFolder, "restore.stamp");

    public RestartRequest Restart => new(Profile.ResolvedEnvPrefix);

    // The repo is the first folder up from start that holds launcher.json.
    public static string? FindRoot(string start)
    {
        for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, GameProfile.FileName)))
            {
                return folder.FullName;
            }
        }

        return null;
    }

    private string DefaultOutputFolder(string configuration) => Path.Combine(GameFolder, "bin", configuration, Profile.TargetFramework);

    // A path written relative to the repo, such as one in launcher.json.
    public string FromRoot(string relative) => Path.GetFullPath(Path.Combine(Root, relative));

    private string ProjectFolder(string project) => FromRoot(Path.GetDirectoryName(project) ?? "");
}
