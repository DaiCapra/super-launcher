namespace Super.Launcher.Tests;

// A game folder under the temp folder with a minimal launcher.json, deleted with everything in it on Dispose.
internal sealed class TestGameFolder : IDisposable
{
    public const string MinimalLauncherJson = """{ "name": "Test", "gameProject": "src/Test.csproj" }""";

    public TestGameFolder(string launcherJson = MinimalLauncherJson)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, GameProfile.FileName), launcherJson);
    }

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "super-launcher-test-" + Guid.NewGuid());

    public RepoPaths Paths => new(Root, GameProfile.Load(Root));

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
