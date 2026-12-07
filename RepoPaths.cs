using System.IO;

namespace Super.Launcher;

// Where things are in a game's repo, and in the Super checkout beside it.
public sealed record RepoPaths(string Root, GameProfile Profile, bool RestartSlot = false)
{
    public string? Super => Profile.EngineFolder == "" ? null : Path.GetFullPath(Path.Combine(Root, Profile.EngineFolder));
    public string GameFolder => Path.GetFullPath(Path.Combine(Root, Path.GetDirectoryName(Profile.GameProject) ?? ""));
    public string[] LibraryFolders => [.. Profile.Libraries.Select(project => Path.GetFullPath(Path.Combine(Root, Path.GetDirectoryName(project) ?? "")))];
    public string Logs => Path.Combine(Root, "logs");
    public string Dist => Path.Combine(Root, "dist");
    public string PublishFolder => Path.Combine(Dist, Profile.Name);
    public string PublishedExe => Path.Combine(PublishFolder, Profile.ResolvedExeName + ".exe");
    public string SettingsFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Super.Launcher", Profile.Name, "settings.json");

    public IEnumerable<string> SourceFolders => Profile.SourceFolders.Select(folder => Path.Combine(Root, folder));

    public string[] ProjectFiles => Profile.ProjectFiles is { } files
        ? [.. files.Select(file => Path.GetFullPath(Path.Combine(Root, file)))]
        : [.. new[] { "Directory.Build.props", Profile.GameProject }.Concat(Profile.Libraries)
            .Select(file => Path.GetFullPath(Path.Combine(Root, file)))];

    public string? ArtifactsPath => RestartSlot ? Path.Combine(GameFolder, "bin", "restart") : null;
    private string StampFolder => ArtifactsPath ?? Path.Combine(GameFolder, "obj");

    public string OutputFolder(string configuration) => ArtifactsPath is { } artifacts
        ? Path.Combine(artifacts, "bin", Profile.ResolvedExeName, configuration.ToLowerInvariant())
        : Path.Combine(GameFolder, "bin", configuration, Profile.TargetFramework);

    public string SaveFolder(string configuration) =>
        Path.Combine(GameFolder, "bin", configuration, Profile.TargetFramework, "saves");

    public string GameExe(string configuration) => Path.Combine(OutputFolder(configuration), Profile.ResolvedExeName + ".exe");

    // Why content doesn't count as cooked, such as "no Erdenstone.exe", or null when it does.
    public string? MissingContent(string configuration)
    {
        if (!File.Exists(GameExe(configuration)))
        {
            return $"no {Path.GetFileName(GameExe(configuration))}";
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

    // A library's sources stamp: "library" for LibraryProject (as Trains has), else "library-<csproj name>".
    public string LibraryStampFile(string project, string configuration) => SourcesStampFile(
        project == Profile.LibraryProject ? "library" : "library-" + Path.GetFileNameWithoutExtension(project), configuration);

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
}
