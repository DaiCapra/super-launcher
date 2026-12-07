namespace Super.Launcher;

// The Settings view's tabs, from "settings" in launcher.json. Each edits one of the game's JSON files.
public sealed class SettingsProfile
{
    public SettingsTabProfile[] Tabs { get; set; } = [];

    // Keys never shown, such as "kind". Matched by key name or by full path.
    public string[] Hidden { get; set; } = ["kind"];

    // Values offered for a string field, by key name or by full path, such as "logLevel": ["Debug", "Information"].
    public Dictionary<string, string[]> Choices { get; set; } = [];

    public bool IsHidden(string path) => Matches(Hidden, path);

    public string[]? ChoicesFor(string path) =>
        Choices.TryGetValue(path, out var byPath) ? byPath : Choices.TryGetValue(SettingsPath.Key(path), out var byKey) ? byKey : null;

    private static bool Matches(string[] names, string path) => names.Contains(path) || names.Contains(SettingsPath.Key(path));
}

// One tab. Kind picks the editor (see SettingsPages); left out, it's "overrides" when Overrides is set and "file" otherwise.
public sealed class SettingsTabProfile
{
    public string Name { get; set; } = "";

    public string? Kind { get; set; }

    // The JSON file the tab edits, relative to the repo root.
    public string File { get; set; } = "";

    // For "overrides": the file whose values the tab's file overrides, field by field (pinned paths).
    public string? Overrides { get; set; }

    // A line shown above the fields, such as when the game reads the file.
    public string? Note { get; set; }

    public string ResolvedKind => Kind ?? (Overrides is null ? SettingsPages.File : SettingsPages.Overrides);
}

// Dotted paths into a settings file: "world.worldSize.width".
public static class SettingsPath
{
    public static string Join(string parent, string key) => parent == "" ? key : parent + "." + key;

    public static string Key(string path) => path[(path.LastIndexOf('.') + 1)..];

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
