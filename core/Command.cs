namespace Super.Launcher;

// One process to run. Quiet hides its output (a fast build whose errors a full build shows again).
// WritesStamp: when it succeeds, the plan's stamp is written to the plan's stamp file.
// SourceStamps: files to write when it succeeds, with their text (the sources stamps of what it built).
// Files: files to write before it starts, with their text (the project a fast build runs).
// Raised: runs above normal priority, so other work on the machine (a test run) doesn't slow it.
public sealed record Command(
    string Label,
    string FileName,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,
    string WorkingDirectory,
    bool Quiet = false,
    bool WritesStamp = false,
    IReadOnlyDictionary<string, string>? SourceStamps = null,
    IReadOnlyDictionary<string, string>? Files = null,
    bool Raised = false)
{
    public override string ToString() => $"{FileName} {string.Join(' ', Arguments)}";
}
