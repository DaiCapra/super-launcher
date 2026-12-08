using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Super.Launcher;

// One settings JSON file, edited by dotted path. Saving keeps key order, the numbers' text ("1.0" stays "1.0"),
// two-space indents and the file's line endings, so an edit only changes its own line in git.
public sealed class SettingsDocument
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private string _newLine;
    private bool _finalNewLine;

    private SettingsDocument(string path, JsonObject root, string newLine, bool finalNewLine)
    {
        Path = path;
        Root = root;
        _newLine = newLine;
        _finalNewLine = finalNewLine;
    }

    public string Path { get; }

    public JsonObject Root { get; private set; }

    // Edits not yet written.
    public bool Dirty { get; private set; }

    // The file's write time when it was last read or written, to tell when something else changed it.
    public DateTime WrittenAt { get; private set; }

    public static SettingsDocument Parse(string path, string text)
    {
        var root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
            as JsonObject ?? throw new JsonException("The file isn't a JSON object.");
        string newLine = text.Contains("\r\n") ? "\r\n" : "\n";
        return new SettingsDocument(path, root, newLine, text.EndsWith('\n'));
    }

    // Throws for a missing or broken file.
    public static SettingsDocument Load(string path)
    {
        var document = Parse(path, File.ReadAllText(path));
        document.WrittenAt = File.GetLastWriteTimeUtc(path);
        return document;
    }

    public bool ChangedOnDisk => File.Exists(Path) && File.GetLastWriteTimeUtc(Path) != WrittenAt;

    public JsonNode? Get(string path)
    {
        JsonNode? node = Root;
        foreach (string key in path.Split('.'))
        {
            node = node is JsonObject parent && parent.TryGetPropertyValue(key, out var child) ? child : null;
            if (node is null)
            {
                return null;
            }
        }

        return node;
    }

    public bool Has(string path) => Parent(path, create: false) is { } parent && parent.ContainsKey(SettingsPath.Key(path));

    // Sets the value at path, a copy of value. Missing parent objects are made. False when it already held that value.
    public bool Set(string path, JsonNode? value)
    {
        var parent = Parent(path, create: true)!;
        string key = SettingsPath.Key(path);
        if (parent.TryGetPropertyValue(key, out var old) && JsonNode.DeepEquals(old, value))
        {
            return false;
        }

        parent[key] = value?.DeepClone();
        Dirty = true;
        return true;
    }

    // Replaces the whole document, as when the overrides are reset.
    public void Replace(JsonObject root)
    {
        Root = root;
        Dirty = true;
    }

    public void MarkDirty() => Dirty = true;

    public string Text()
    {
        string text = Root.ToJsonString(WriteOptions).Replace("\n", _newLine);
        return _finalNewLine ? text + _newLine : text;
    }

    public void Save()
    {
        File.WriteAllText(Path, Text(), new UTF8Encoding(false));
        WrittenAt = File.GetLastWriteTimeUtc(Path);
        Dirty = false;
    }

    // A number for a field whose current value is current, from what was typed: null when it isn't one. A whole number
    // field takes only whole numbers, since the game reads it into an int.
    public static JsonNode? Number(string text, JsonNode? current)
    {
        text = text.Trim();
        bool whole = current is JsonValue value && value.GetValueKind() == JsonValueKind.Number && IsWhole(value.ToJsonString());
        bool ok = whole
            ? long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)
            : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number);
        try
        {
            return ok ? JsonNode.Parse(text) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // A field edited as one value: anything but an object, and colours ({r, g, b, a}).
    public static bool IsLeaf(JsonNode? node) => node is not JsonObject value || IsColor(value);

    public static bool IsColor(JsonNode? node) => node is JsonObject value && value.Count == 4
        && new[] { "r", "g", "b", "a" }.All(key => value[key] is JsonValue part && part.GetValueKind() == JsonValueKind.Number);

    // An array of colours, edited as swatches.
    public static bool IsPalette(JsonNode? node) => node is JsonArray { Count: > 0 } list && list.All(IsColor);

    // The paths of every leaf under root, depth first in file order.
    public static IEnumerable<string> Leaves(JsonObject root, string prefix = "")
    {
        foreach (var (key, value) in root)
        {
            string path = SettingsPath.Join(prefix, key);
            if (IsLeaf(value))
            {
                yield return path;
            }
            else
            {
                foreach (string child in Leaves((JsonObject)value!, path))
                {
                    yield return child;
                }
            }
        }
    }

    private static bool IsWhole(string json) => !json.Contains('.') && !json.Contains('e') && !json.Contains('E');

    private JsonObject? Parent(string path, bool create)
    {
        int cut = path.LastIndexOf('.');
        if (cut < 0)
        {
            return Root;
        }

        JsonObject parent = Root;
        foreach (string key in path[..cut].Split('.'))
        {
            if (parent[key] is JsonObject child)
            {
                parent = child;
            }
            else if (create)
            {
                var made = new JsonObject();
                parent[key] = made;
                parent = made;
            }
            else
            {
                return null;
            }
        }

        return parent;
    }
}
