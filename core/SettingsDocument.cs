using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Super.Launcher;

// One settings JSON file, edited by dotted path. Saving keeps key order, the numbers' text ("1.0" stays "1.0"),
// two-space indents, vectors on one line and the file's line endings, so an edit only changes its own line in git.
public sealed partial class SettingsDocument
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _newLine;
    private readonly bool _finalNewLine;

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
        var root = JsonNode.Parse(text, documentOptions: LenientJson.Options)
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

    public JsonNode? Get(string path) => Parent(path, create: false)?[SettingsPath.Key(path)];

    public bool Has(string path) => Parent(path, create: false)?.ContainsKey(SettingsPath.Key(path)) == true;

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
        string text = IndentedVector().Replace(Root.ToJsonString(WriteOptions), OnOneLine).Replace("\n", _newLine);
        return _finalNewLine ? text + _newLine : text;
    }

    public void Save()
    {
        File.WriteAllText(Path, Text(), new UTF8Encoding(false));
        WrittenAt = File.GetLastWriteTimeUtc(Path);
        Dirty = false;
    }

    // A number for a field whose current value is current, from what was typed: null when it isn't one. A whole number
    // field takes only whole numbers, since the game reads it into an int. A decimal comma ("0,1") is read as a point.
    public static JsonNode? Number(string text, JsonNode? current)
    {
        bool whole = current is JsonValue value && value.GetValueKind() == JsonValueKind.Number && IsWhole(value.ToJsonString());
        text = whole ? text.Trim() : text.Trim().Replace(',', '.');
        bool ok = whole
            ? long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)
            : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number);
        try
        {
            return ok ? JsonNode.Parse(!whole && IsWhole(text) ? text + ".0" : text) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static JsonNode? MultiplyNumber(string factor, JsonNode? current)
    {
        if (current?.GetValueKind() != JsonValueKind.Number)
        {
            return null;
        }

        string original = current.ToJsonString();
        factor = factor.Replace(',', '.');
        var culture = CultureInfo.InvariantCulture;
        if (IsWhole(original))
        {
            if (!long.TryParse(original, culture, out long whole)
                || !decimal.TryParse(factor, NumberStyles.Float, culture, out decimal multiplier))
            {
                return null;
            }

            try
            {
                decimal result = whole * multiplier;
                return decimal.IsInteger(result) && result >= long.MinValue && result <= long.MaxValue
                    ? JsonValue.Create((long)result)
                    : null;
            }
            catch (OverflowException)
            {
                return null;
            }
        }

        return double.TryParse(original, NumberStyles.Float, culture, out double value)
            && double.TryParse(factor, NumberStyles.Float, culture, out double scale)
            ? Number((value * scale).ToString("R", culture), current)
            : null;
    }

    // A field edited as one value: anything but an object, and colours ({r, g, b, a}).
    public static bool IsLeaf(JsonNode? node) => node is not JsonObject value || IsColor(value);

    public static bool IsColor(JsonNode? node) => node is JsonObject value && value.Count == 4
        && new[] { "r", "g", "b", "a" }.All(key => value[key] is JsonValue part && part.GetValueKind() == JsonValueKind.Number);

    // A short array of numbers, such as a size or a position: edited as a row of boxes and written on one line.
    public static bool IsVector(JsonNode? node) => node is JsonArray { Count: >= 2 and <= 4 } list
        && list.All(item => item is JsonValue value && value.GetValueKind() == JsonValueKind.Number);

    // An array of colours, edited as swatches.
    public static bool IsPalette(JsonNode? node) => node is JsonArray { Count: > 0 } list && list.All(IsColor);

    // The paths of every leaf under root, depth first in file order.
    public static IEnumerable<string> Leaves(JsonObject root, string prefix = "") => root.SelectMany(pair =>
    {
        string path = SettingsPath.Join(prefix, pair.Key);
        return IsLeaf(pair.Value) ? new[] { path } : Leaves((JsonObject)pair.Value!, path);
    });

    // A vector as the writer spreads it, one number per line. A string can't hold a raw newline, so this never matches inside one.
    [GeneratedRegex(@"\[\n(?:[ ]*-?\d[\d.eE+-]*,\n){1,3}[ ]*-?\d[\d.eE+-]*\n[ ]*\]")]
    private static partial Regex IndentedVector();

    private static string OnOneLine(Match vector) => "[" + string.Join(", ", vector.Value[1..^1].Split(',').Select(part => part.Trim())) + "]";

    private static bool IsWhole(string json) => !json.Contains('.') && !json.Contains('e') && !json.Contains('E');

    private JsonObject? Parent(string path, bool create)
    {
        JsonObject parent = Root;
        foreach (string key in path.Split('.')[..^1])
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
