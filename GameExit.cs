namespace Super.Launcher;

public static class GameExit
{
    // Whether a game (or dotnet watch, when watches) that exited with code failed. A running game can return -1 on
    // close. Before a window opens, or with a reported error, it still indicates failure.
    public static bool Failed(int code, bool watches, bool openedWindow, bool reportedError)
    {
        bool closedNormally = !watches && code == -1 && openedWindow && !reportedError;
        return code != 0 && !closedNormally;
    }
}
