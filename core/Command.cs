namespace Super.Launcher;

// One process to run. Quiet hides its output (a fast build whose errors a full build shows again).
// WritesStamp: when it succeeds, the plan's stamp is written to the plan's stamp file.
// SourceStamps: files to write when it succeeds, with their text (the sources stamps of what it built).
public sealed record Command(
    string Label,
    string FileName,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,
    string WorkingDirectory,
    bool Quiet = false,
    bool WritesStamp = false,
    IReadOnlyDictionary<string, string>? SourceStamps = null)
{
    public override string ToString() => $"{FileName} {string.Join(' ', Arguments)}";
}
