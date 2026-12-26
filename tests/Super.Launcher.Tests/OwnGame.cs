namespace Super.Launcher.Tests;

// A game folder with its own generated name, so its settings folder under the user's profile is its own too, removed on Dispose.
// extraJson is more launcher.json properties, starting with a comma.
internal class OwnGame(string extraJson = "", string namePrefix = "LauncherTest")
    : TestGameFolder(LauncherJson(namePrefix + Guid.NewGuid().ToString("N")[..8], extraJson))
{
    public string Name => Paths.Profile.Name;

    public override void Dispose()
    {
        string settings = Path.GetDirectoryName(Paths.SettingsFile)!;
        base.Dispose();
        if (Directory.Exists(settings))
        {
            Directory.Delete(settings, recursive: true);
        }
    }

    private static string LauncherJson(string name, string extraJson) =>
        $$"""{ "name": "{{name}}", "gameProject": "src/{{name}}.csproj"{{extraJson}} }""";
}
