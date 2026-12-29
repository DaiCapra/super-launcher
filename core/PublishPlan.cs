using System.IO;

namespace Super.Launcher;

// Build exe: a self-contained, ahead-of-time compiled Release build in dist\<name> and a one-frame smoke test.
// Native: compiled by Native AOT with the game's own script, in dist\<name>-native.
public sealed class PublishPlan
{
    public required Command Publish { get; init; }
    public required Command SmokeTest { get; init; }
    public required string Folder { get; init; }

    public static PublishPlan Create(RepoPaths paths, bool native = false)
    {
        if (native && paths.Profile.NativePublishScript is { } script)
        {
            var command = new Command("Publish native", "pwsh",
                ["-NoProfile", "-File", paths.FromRoot(script), "-Output", paths.NativePublishFolder],
                LaunchPlan.BuildEnvironment(), paths.Root);
            return Create(paths, command, paths.NativePublishFolder, paths.NativePublishedExe);
        }

        return Create(paths, LaunchPlan.Dotnet(paths, "Publish",
            ["publish", paths.GameFolder, "-c", "Release", "-r", Platform.PublishRuntimeId, "--self-contained", "--artifacts-path", paths.PublishArtifacts, "-o", paths.PublishFolder, "-nologo", "-v:q"]),
            paths.PublishFolder, paths.PublishedExe);
    }

    private static PublishPlan Create(RepoPaths paths, Command publish, string folder, string exe)
    {
        return new PublishPlan
        {
            Publish = publish,
            Folder = folder,
            SmokeTest = new Command(
                "Smoke test",
                exe,
                [.. paths.Profile.SmokeArguments.Select(argument => argument
                    .Replace("{dist}", paths.Dist)
                    .Replace("{temp}", Path.TrimEndingDirectorySeparator(Path.GetTempPath())))],
                new Dictionary<string, string?>(),
                folder),
        };
    }
}
