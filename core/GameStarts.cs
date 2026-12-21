namespace Super.Launcher;

// How the game starts: through its main menu, straight into a new world, or from the newest quicksave.
public enum StartKind
{
    Normal,
    QuickStart,
    Quickload,
}

// The game's arguments for each start, from "starts" in launcher.json. A start left out (null) can't be picked.
public sealed class GameStarts
{
    public string[]? Normal { get; set; }
    public string[]? QuickStart { get; set; }
    public string[]? Quickload { get; set; }

    public string[]? Arguments(StartKind kind) => kind switch
    {
        StartKind.Normal => Normal,
        StartKind.QuickStart => QuickStart,
        _ => Quickload,
    };

    public bool Has(StartKind kind) => Arguments(kind) is not null;
}
