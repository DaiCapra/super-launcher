using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Super.Launcher;

public enum LaunchMode
{
    Run,
    HotReload,
    LoadSave,
}

// What the window edits. Saved between runs.
public sealed class LaunchSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public LaunchMode Mode { get; set; } = LaunchMode.Run;
    public StartKind Start { get; set; } = StartKind.QuickStart;
    public bool Release { get; set; }
    public bool ForceFullBuild { get; set; }

    // Build exe and Run exe use the game compiled by Native AOT (GameProfile.NativePublishScript).
    public bool NativeExe { get; set; }
    public string Seed { get; set; } = "";
    public string Graphics { get; set; } = "";
    public string DebugChannels { get; set; } = "";
    public bool TieredJit { get; set; } = true;
    public bool GpuCrashDumps { get; set; }
    public bool EmbedGame { get; set; }
    public bool CoverTaskbar { get; set; }
    public string ExtraArgs { get; set; } = "";
    public bool ShowLogInfo { get; set; } = true;
    public bool ShowLogWarnings { get; set; } = true;
    public bool ShowLogErrors { get; set; } = true;

    // The Recorder tab: where the Record button saves videos ("" for the game's gameRecordFolder; a relative path starts
    // at the repo), what it names them (see RecorderOutput), their frame rate and the height they are scaled to (0 for
    // the size of the game's window).
    public string RecordFolder { get; set; } = "";
    public string RecordFileName { get; set; } = RecorderOutput.DefaultName;
    public int RecordFramesPerSecond { get; set; } = 60;
    public int RecordHeight { get; set; }

    // The open tab of the Settings view, by name.
    public string SettingsTab { get; set; } = "";

    // The picked launch configuration's name, "" for none.
    public string ConfigurationName { get; set; } = "";

    // The picked renderer's name (GameProfile.Renderers), "" for the game's default.
    public string Renderer { get; set; } = "";

    // The names of the ticked switches (GameProfile.Switches).
    public string[] Switches { get; set; } = [];

    // Set for one start by a restart request from the game: true loads the quicksave, false starts a new world. Null follows the mode.
    [JsonIgnore]
    public bool? LoadOverride { get; set; }

    public bool Watches => Mode is LaunchMode.HotReload or LaunchMode.LoadSave;

    // Release only applies to Run: hot reload wants the Debug build.
    public string Configuration => Release && !Watches ? "Release" : "Debug";

    // Missing or broken settings give the defaults.
    public static LaunchSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                return JsonSerializer.Deserialize<LaunchSettings>(File.ReadAllText(path), JsonOptions) ?? new LaunchSettings();
            }
        }
        catch (Exception exception) when (exception is JsonException || Failure.IsFile(exception))
        {
        }

        return new LaunchSettings();
    }

    public void Save(string path) => TextFile.Write(path, JsonSerializer.Serialize(this, JsonOptions));
}
