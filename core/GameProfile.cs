using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Super.Launcher;

// What the launcher needs to know about a game. Read from launcher.json in the game's repo root. Paths are relative to the root.
public sealed class GameProfile
{
    public const string FileName = "launcher.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    // Shown in the title bar and used for the settings folder, and the dist folder.
    public string Name { get; set; } = "";

    // The csproj of the game exe, such as "src/Trains.Super.csproj".
    public string GameProject { get; set; } = "";

    // A csproj the game depends on that is built on its own in a fast build, such as "engine/Trains.Engine.csproj". Null for none.
    public string? LibraryProject { get; set; }

    // Projects the game depends on, built in this order on their own in a fast build, such as "src/EventBus/EventBus.csproj".
    public string[] LibraryProjects { get; set; } = [];

    // The exe's name without .exe. Defaults to the game project's name.
    public string? ExeName { get; set; }

    // Folders besides the game's and the library's whose files make the game need a rebuild, such as "data".
    public string[] SourceFolders { get; set; } = [];

    // Folders inside those that no build reads, such as "assets/downloads". Their files are never looked at.
    public string[] SourceExcludes { get; set; } = [];

    // The Super checkout. A change in it forces a full build. "" for none.
    public string EngineFolder { get; set; } = "../super";

    // Files whose change forces a full build. Defaults to Directory.Build.props and the two projects.
    public string[]? ProjectFiles { get; set; }

    // False to always run a full dotnet build on Play. For games whose dependencies a fast build, which builds no references, would leave stale.
    public bool FastBuild { get; set; } = true;

    // An MSBuild property set to true to skip the content cook (a fast build). Null when the game has none.
    public string? SkipCookProperty { get; set; }

    // A file in the build output that exists once content is cooked. Null when the game has no cook step.
    public string? ContentMarker { get; set; }

    // Names the environment variables and markers the game uses to talk to the launcher: {PREFIX}_LAUNCHER and so on.
    public string? EnvPrefix { get; set; }

    // Values for the game's --graphics option. The first choice is always the game's default.
    public string[] GraphicsProfiles { get; set; } = [];

    // Named ways to start the game, picked from a dropdown. See LaunchConfiguration.
    public LaunchConfiguration[] Configurations { get; set; } = [];

    // Checkboxes on the Play tab, each adding its arguments while ticked. See LaunchSwitch.
    public LaunchSwitch[] Switches { get; set; } = [];

    // What the game can draw with, such as Vulkan, picked from a dropdown. Empty hides it.
    public LaunchSwitch[] Renderers { get; set; } = [];

    // The arguments for each way to start the game. Null hides the start choice.
    public GameStarts? Starts { get; set; }

    // The game reads SUPER_LAUNCHER_MUTE_FILE to follow the toolbar's mute switch.
    public bool GameSoundToggle { get; set; }

    // Where the toolbar's Record button saves videos of the running game, relative to the repo root. The game reads
    // SUPER_LAUNCHER_RECORD_FILE: while that file exists, it records to the mp4 the file names. Null hides the button.
    public string? GameRecordFolder { get; set; }

    // The Settings tab's tabs, each editing one of the game's JSON files. Null hides the Settings tab.
    public SettingsProfile? Settings { get; set; }

    // The Recordings tab: the game's script that lists and makes recordings. Null hides the tab.
    public RecordingsProfile? Recordings { get; set; }

    public string TargetFramework { get; set; } = "net10.0";

    // The game's arguments for the smoke test of the published exe. {dist} is the dist folder, {temp} the system's temp folder.
    public string[] SmokeArguments { get; set; } = ["--seed", "1", "--size", "640x360", "--screenshot", "{temp}/super-launcher-smoke.png"];

    // A PowerShell script, relative to the repo root, that publishes the game compiled by Native AOT for Build exe's
    // "Native exe" option. Run as `pwsh <script> -Output <folder>`. Null hides the option.
    public string? NativePublishScript { get; set; }

    // Every library csproj in build order: LibraryProject first, then LibraryProjects.
    [JsonIgnore]
    public string[] Libraries => [.. LibraryProjects.Prepend(LibraryProject).OfType<string>().Distinct()];

    // The configuration with this name, or null for none or an unknown one.
    public LaunchConfiguration? Configuration(string name) =>
        name == "" ? null : Configurations.FirstOrDefault(configuration => configuration.Name == name);

    // The renderer with this name, or null for the game's default or an unknown one.
    public LaunchSwitch? Renderer(string name) => name == "" ? null : Renderers.FirstOrDefault(renderer => renderer.Name == name);

    [JsonIgnore]
    public string ResolvedExeName => ExeName ?? Path.GetFileNameWithoutExtension(GameProject);

    [JsonIgnore]
    public string ResolvedEnvPrefix => (EnvPrefix ?? Name).ToUpperInvariant();

    public static GameProfile Load(string root)
    {
        string file = Path.Combine(root, FileName);
        var profile = JsonSerializer.Deserialize<GameProfile>(File.ReadAllText(file), JsonOptions)
            ?? throw new JsonException($"{file} is empty.");
        if (profile.Name == "" || profile.GameProject == "")
        {
            throw new JsonException($"{file} needs \"name\" and \"gameProject\".");
        }

        CheckNames(file, "configuration", profile.Configurations.Select(configuration => configuration.Name));
        CheckNames(file, "switch", profile.Switches.Select(item => item.Name), "switches");
        CheckNames(file, "renderer", profile.Renderers.Select(renderer => renderer.Name));

        if (profile.Settings is { } settings)
        {
            if (settings.Tabs.Any(tab => string.IsNullOrWhiteSpace(tab.Name) || tab.AllFiles.Length == 0))
            {
                throw new JsonException($"{file}: every settings tab needs a \"name\" and a \"file\".");
            }

            CheckNames(file, "settings tab", settings.Tabs.Select(tab => tab.Name));
        }

        if (profile.Recordings is { } recordings && string.IsNullOrWhiteSpace(recordings.Script))
        {
            throw new JsonException($"{file}: \"recordings\" needs a \"script\".");
        }

        return profile;
    }

    // Every item needs a name, and one of its own.
    private static void CheckNames(string file, string kind, IEnumerable<string> names, string? plural = null)
    {
        string[] all = [.. names];
        if (all.Any(string.IsNullOrWhiteSpace))
        {
            throw new JsonException($"{file}: every {kind} needs a \"name\".");
        }

        if (all.GroupBy(name => name).FirstOrDefault(group => group.Count() > 1) is { } twice)
        {
            throw new JsonException($"{file}: two {plural ?? kind + "s"} are named \"{twice.Key}\".");
        }
    }
}
