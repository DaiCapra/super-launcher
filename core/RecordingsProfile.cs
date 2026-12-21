namespace Super.Launcher;

// The Recordings tab, from "recordings" in launcher.json. The game's script lists and makes its recordings.
public sealed class RecordingsProfile
{
    // A PowerShell script, relative to the repo root. Run as `pwsh <script> -List -Json` to list the recordings
    // and as `pwsh <script> id1 id2 ...` to make them (no ids: all).
    public string Script { get; set; } = "";

    // Where the script writes the result of each recording, relative to the repo root. Watched to refresh the list.
    public string Results { get; set; } = "out/recordings/results.json";

    // Folders of source files, relative to the repo root, where a recording's id appears as a string literal. "Open code"
    // opens the first file there that names the id, at that line. Empty hides the menu entry.
    public string[] Sources { get; set; } = [];

    // The editor's command, run as `<editor> -g <file>:<line>`.
    public string Editor { get; set; } = "code";
}
