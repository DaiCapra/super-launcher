using System.IO;

namespace Super.Launcher;

// Build exe: a self-contained, ahead-of-time compiled Release build in dist\<name>, a one-frame smoke test, and a zip.
public sealed class PublishPlan
{
    public required Command Publish { get; init; }
    public required Command SmokeTest { get; init; }
    public required string ZipPath { get; init; }

    public static PublishPlan Create(RepoPaths paths, DateTime date, string commit)
    {
        string exe = Path.Combine(paths.PublishFolder, paths.Profile.ResolvedExeName + ".exe");
        return new PublishPlan
        {
            Publish = LaunchPlan.Dotnet(paths, "Publish",
                ["publish", paths.GameFolder, "-c", "Release", "-r", "win-x64", "--self-contained", "-o", paths.PublishFolder, "-nologo", "-v:q"]),
            SmokeTest = new Command(
                "Smoke test",
                exe,
                [.. paths.Profile.SmokeArguments.Select(argument => argument.Replace("{dist}", paths.Dist))],
                new Dictionary<string, string?>(),
                paths.PublishFolder),
            ZipPath = Path.Combine(paths.Dist, $"{paths.Profile.Name}-{date:yyyy-MM-dd}-{commit}.zip"),
        };
    }
}
