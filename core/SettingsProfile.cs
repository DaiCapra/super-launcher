namespace Super.Launcher;

// The Settings view's tabs, from "settings" in launcher.json. Each edits one of the game's JSON files.
public sealed class SettingsProfile
{
    public SettingsTabProfile[] Tabs { get; set; } = [];

    // Keys never shown, such as "kind". Matched by key name or by full path.
    public string[] Hidden { get; set; } = ["kind"];

    // Values offered for a string field, by key name or by full path, such as "logLevel": ["Debug", "Information"].
    public Dictionary<string, string[]> Choices { get; set; } = [];

    public bool IsHidden(string path) => Hidden.Contains(path) || Hidden.Contains(SettingsPath.Key(path));

    public string[]? ChoicesFor(string path) => SettingsPath.Find(Choices, path);
}

// One tab. Kind picks the editor (see SettingsKind); left out, it's "overrides" when Overrides is set and "file" otherwise.
public sealed class SettingsTabProfile
{
    public string Name { get; set; } = "";

    public string? Kind { get; set; }

    // The JSON file the tab edits, relative to the repo root.
    public string File { get; set; } = "";

    // For "curves": the JSON files whose curves the tab shows, relative to the repo root. Left out, it's File.
    public string[] Files { get; set; } = [];

    // For "curves": the keys a curve is held under. Left out, "curve" and "ease".
    public string[]? CurveKeys { get; set; }

    // For "overrides": the file whose values the tab's file overrides, field by field (pinned paths).
    public string? Overrides { get; set; }

    // A line shown above the fields, such as when the game reads the file.
    public string? Note { get; set; }

    // What a field or group does, by key name or by full path, shown when the pointer rests on its name.
    public Dictionary<string, string> Tips { get; set; } = [];

    public string? TipFor(string path) => SettingsPath.Find(Tips, path);

    public string ResolvedKind => Kind ?? (Overrides is null ? SettingsKind.File : SettingsKind.Overrides);

    // Every file the tab reads: File, then Files.
    public string[] AllFiles => [.. new[] { File }.Concat(Files).Where(file => !string.IsNullOrWhiteSpace(file)).Distinct()];
}

// The names a tab's "kind" can have; the launcher's SettingsPages maps each to an editor.
public static class SettingsKind
{
    public const string File = "file";
    public const string Overrides = "overrides";
    public const string Curves = "curves";
}

// Dotted paths into a settings file: "world.worldSize.width".
public static class SettingsPath
{
    public static string Join(string parent, string key) => parent == "" ? key : parent + "." + key;

    public static string Key(string path) => path[(path.LastIndexOf('.') + 1)..];

    // The value for a path in a map keyed by full path or by key name, the full path first.
    public static T? Find<T>(Dictionary<string, T> map, string path) where T : class =>
        map.TryGetValue(path, out var byPath) ? byPath : map.GetValueOrDefault(Key(path));

    // "worldSize" → "World Size", "debugShowHidden" → "Debug Show Hidden", as Unity's inspector names fields.
    public static string Label(string key)
    {
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < key.Length; i++)
        {
            char c = key[i];
            if (c == '_')
            {
                continue;
            }

            bool wordStart = i > 0 && char.IsUpper(c) && (char.IsLower(key[i - 1]) || char.IsDigit(key[i - 1]) || i + 1 < key.Length && char.IsLower(key[i + 1]) && char.IsUpper(key[i - 1]))
                || i > 0 && char.IsDigit(c) && !char.IsDigit(key[i - 1]);
            if (wordStart && text.Length > 0)
            {
                text.Append(' ');
            }

            text.Append(text.Length == 0 ? char.ToUpperInvariant(c) : c);
        }

        return text.ToString();
    }
}
