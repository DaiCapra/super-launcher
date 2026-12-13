namespace Super.Launcher;

// One curve found in a file: where it is, what to call it, and its value's own text.
public sealed class CurveEntry
{
    // The path to the value: keys and array indices, each after a '/'.
    public required string Pointer { get; init; }

    // The objects above it, an array's items by their "id" or "name": "TreeFall › tracks 1".
    public required string Label { get; init; }

    // The plain values beside it: "channel rotation · part leaves · to 90".
    public required string Detail { get; init; }

    public required string Key { get; init; }

    public required CurveShape Shape { get; init; }

    // The value as the file spells it.
    public required string Text { get; init; }

    // Where Text is in the file's bytes.
    internal int Start { get; init; }

    internal int End { get; init; }
}
