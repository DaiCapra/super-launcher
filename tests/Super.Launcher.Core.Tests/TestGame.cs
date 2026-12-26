using static Super.Launcher.Tests.TestPaths;

namespace Super.Launcher.Tests;

internal static class TestGame
{
    public static readonly GameProfile Profile = new()
    {
        Name = "Trains",
        GameProject = "src/Trains.Super.csproj",
        LibraryProject = "engine/Trains.Engine.csproj",
        SourceFolders = ["data"],
        SkipCookProperty = "TrainsSkipCook",
        ContentMarker = "content.dev.json",
    };

    public static readonly RepoPaths Paths = new(P(@"C:\repo\trains"), Profile);

    // Loads a launcher.json with this text from a new repo folder.
    public static GameProfile Load(string launcherJson)
    {
        using var repo = new TempFolder();
        repo.Write(GameProfile.FileName, launcherJson);
        return GameProfile.Load(repo.Root);
    }

    // Loads a launcher.json that has what every game needs, and these entries.
    public static GameProfile LoadWith(string entries) =>
        Load($$"""{ "name": "Trains", "gameProject": "src/Trains.Super.csproj", {{entries}} }""");
}
