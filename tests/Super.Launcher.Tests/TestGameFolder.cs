namespace Super.Launcher.Tests;

// A game folder under the temp folder with a minimal launcher.json, deleted with everything in it on Dispose.
internal sealed class TestGameFolder : IDisposable
{
    public const string MinimalLauncherJson = """{ "name": "Test", "gameProject": "src/Test.csproj" }""";

    private readonly bool _ownSettings;

    // ownSettings: the game's name is a unique generated one, so its settings folder under the user's profile is removed too.
    public TestGameFolder(string launcherJson = MinimalLauncherJson, bool ownSettings = false)
    {
        _ownSettings = ownSettings;
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, GameProfile.FileName), launcherJson);
    }

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "super-launcher-test-" + Guid.NewGuid());

    public RepoPaths Paths => new(Root, GameProfile.Load(Root));

    public void Dispose()
    {
        string? settings = _ownSettings ? Path.GetDirectoryName(Paths.SettingsFile) : null;
        // A game that was just killed can hold the folder for a moment.
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(Root, recursive: true);
                break;
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(250);
            }
        }

        if (settings is not null && Directory.Exists(settings))
        {
            Directory.Delete(settings, recursive: true);
        }
    }
}
