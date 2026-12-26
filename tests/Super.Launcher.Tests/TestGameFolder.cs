namespace Super.Launcher.Tests;

// A temporary game folder with a launcher.json, by default a minimal one.
internal class TestGameFolder : TempFolder
{
    public TestGameFolder(string launcherJson = """{ "name": "Test", "gameProject": "src/Test.csproj" }""", bool mayLinger = false)
        : base(mayLinger) => Write(GameProfile.FileName, launcherJson);

    public RepoPaths Paths => new(Root, GameProfile.Load(Root));

    // The main window for this game, shown at a normal size.
    public MainWindow OpenWindow(double width = 920, double height = 640, bool background = false)
    {
        var window = new MainWindow(Paths, background);
        WindowShots.ShowNormal(window, width, height);
        return window;
    }
}
