using System.Text.RegularExpressions;

namespace Super.Launcher;

// Which project a build is at, read from MSBuild's output.
public static partial class BuildProgress
{
    private const string Marker = "launcher-progress";

    // The project a fast build started: the Number-th of Count.
    public sealed record Project(int Number, int Count, string Name);

    // The line of a fast build's project that says which project comes next. High importance, so minimal verbosity shows it.
    public static string Task(int number, int count, string project) =>
        $"    <Message Importance=\"high\" Text=\"{Marker} {number}/{count} {System.Security.SecurityElement.Escape(project)}\" />";

    // The project a fast build's line says it starts, or null for any other line.
    public static Project? Started(string line) => StartedLine().Match(line) is { Success: true } match
        ? new Project(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), match.Groups[3].Value)
        : null;

    // The project MSBuild says it has built ("Super -> C:\...\Super.dll"), or null for any other line.
    public static string? Finished(string line) =>
        FinishedLine().Match(line) is { Success: true } match ? match.Groups[1].Value : null;

    [GeneratedRegex($@"^\s*{Marker} (\d+)/(\d+) (.+?)\s*$")]
    private static partial Regex StartedLine();

    [GeneratedRegex(@"^\s*(\S+) -> .+\.(?:dll|exe)\s*$")]
    private static partial Regex FinishedLine();
}
