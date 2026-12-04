namespace Super.Launcher;

// Requests and save results travel over the game's output. The launcher writes progress to a file unique to the run.
// The names come from the game's env prefix: TRAINS gives TRAINS_LAUNCHER and "[trains:restart]".
public sealed class RestartRequest(string prefix)
{
    private string Tag => prefix.ToLowerInvariant();

    public string EnvironmentVariable => $"{prefix}_LAUNCHER";
    public string StatusVariable => $"{prefix}_RESTART_STATUS";
    public string SavesVariable => $"{prefix}_SAVE_FOLDER";

    public string Marker => $"[{Tag}:restart]";
    private string SaveMarker => $"[{Tag}:restart-saved]";

    public bool? ParseSaveResult(string line) => ParseValue(line, SaveMarker) switch
    {
        "ok" => true,
        "failed" => false,
        _ => null,
    };

    // True to load the quicksave, false for a new world, null when the line isn't a request. dotnet watch may put text
    // before the game's own output, so the marker can be anywhere in the line.
    public bool? Parse(string line) => ParseValue(line, Marker) switch
    {
        "load" => true,
        "new" => false,
        _ => null,
    };

    private static string? ParseValue(string line, string marker)
    {
        int at = line.IndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? null : line[(at + marker.Length)..].Trim();
    }
}
