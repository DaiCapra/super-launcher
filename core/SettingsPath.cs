using System.Text;

namespace Super.Launcher;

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
        var text = new StringBuilder();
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
