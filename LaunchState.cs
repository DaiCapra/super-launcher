namespace Super.Launcher;

// What the folder looks like now: the stamp of Super and the project files, the stamps saved by the last full build and
// restore, and what's missing for content to count as cooked for the build's configuration (null when nothing is).
public sealed record LaunchState(
    string Stamp,
    string SavedBuildStamp,
    string SavedRestoreStamp,
    string? MissingContent,
    SourceState? Sources = null)
{
    public bool ContentCooked => MissingContent is null;
}

// A library's folder, the file its sources stamp is saved to, its stamp now and the one saved by its last build.
public sealed record LibrarySource(string Folder, string StampFile, string Now, string Saved)
{
    public bool Unchanged => Saved != "" && Saved == Now;
}

// The sources stamps of the libraries and the game now, and the ones saved by their last build. "" when there is none.
public sealed record SourceState(IReadOnlyList<LibrarySource> Libraries, string Game, string SavedGame)
{
    public bool GameUnchanged => SavedGame != "" && SavedGame == Game;
}
