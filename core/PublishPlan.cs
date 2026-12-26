using System.IO;

namespace Super.Launcher;

// Build exe: a self-contained, ahead-of-time compiled Release build in dist\<name> and a one-frame smoke test.
public sealed class PublishPlan
{
    public required Command Publish { get; init; }
    public required Command SmokeTest { get; init; }

    public static PublishPlan Create(RepoPaths paths)
    {
        return new PublishPlan
        {
            Publish = LaunchPlan.Dotnet(paths, "Publish",
                ["publish", paths.GameFolder, "-c", "Release", "-r", Platform.PublishRuntimeId, "--self-contained", "--artifacts-path", paths.PublishArtifacts, "-o", paths.PublishFolder, "-nologo", "-v:q"]),
            SmokeTest = new Command(
                "Smoke test",
                paths.PublishedExe,
                [.. paths.Profile.SmokeArguments.Select(argument => argument
                    .Replace("{dist}", paths.Dist)
                    .Replace("{temp}", Path.TrimEndingDirectorySeparator(Path.GetTempPath())))],
                new Dictionary<string, string?>(),
                paths.PublishFolder),
        };
    }
}
