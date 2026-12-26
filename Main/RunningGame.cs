namespace Super.Launcher;

// The game the launcher started, with how it was started and the file it reports a restart's progress through. A new
// game replaces it whole, so none of these facts is left over from the one before.
internal sealed class RunningGame(RunningProcess process, string statusFile, string saveFolder, bool watches, bool inRestartSlot)
{
    private TaskCompletionSource<bool>? _save;

    public RunningProcess Process { get; } = process;

    // The launcher writes a restart's progress here, and the game reads it.
    public string StatusFile { get; } = statusFile;

    public string SaveFolder { get; } = saveFolder;

    // Hot reload: dotnet watch runs the game, so it holds the build's own files and has no window of its own to wait for.
    public bool Watches { get; } = watches;

    // Whether it runs from the restart slot rather than the usual build folder.
    public bool InRestartSlot { get; } = inRestartSlot;

    // Whether its window has been in the Game tab. Once it has gone, the game is closing, not loading.
    public bool WindowShown { get; set; }

    public bool HasExited => Process.HasExited;

    // Whether the game saved, once EndSave says. Called before a restart asks it to save.
    public Task<bool> ExpectSave()
    {
        _save = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        return _save.Task;
    }

    // The game told how its save went, or never will: it exited, or Stop was pressed. Does nothing when none is awaited.
    public void EndSave(bool saved) => _save?.TrySetResult(saved);
}
