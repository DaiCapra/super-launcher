using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Super.Launcher;

// The curves in one JSON file. A curve is a value under one of the given keys ("curve", "ease") that CurveShape reads.
// Setting one replaces only that value's text, so comments and the file's layout stay as they are.
public sealed class CurveFile
{
    public static readonly string[] DefaultKeys = ["curve", "ease"];

    private const int MaxDetails = 5;
    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    private readonly HashSet<string> _keys;
    private readonly bool _byteOrderMark;
    private byte[] _bytes;

    private CurveFile(string path, byte[] bytes, string[]? keys)
    {
        Path = path;
        _keys = new HashSet<string>(keys ?? DefaultKeys, StringComparer.OrdinalIgnoreCase);
        _byteOrderMark = bytes.AsSpan().StartsWith(ByteOrderMark);
        _bytes = _byteOrderMark ? bytes[ByteOrderMark.Length..] : bytes;
        Scan();
    }

    public string Path { get; }

    public IReadOnlyList<CurveEntry> Entries { get; private set; } = [];

    public DateTime WrittenAt { get; private set; }

    public bool ChangedOnDisk => File.Exists(Path) && File.GetLastWriteTimeUtc(Path) != WrittenAt;

    public string Text => Encoding.UTF8.GetString(_bytes);

    // Throws JsonException for text that isn't JSON.
    public static CurveFile Parse(string path, string text, string[]? keys = null) => new(path, Encoding.UTF8.GetBytes(text), keys);

    // Throws for a missing or broken file.
    public static CurveFile Load(string path, string[]? keys = null) =>
        new(path, File.ReadAllBytes(path), keys) { WrittenAt = File.GetLastWriteTimeUtc(path) };

    public CurveEntry? Find(string pointer) => Entries.FirstOrDefault(entry => entry.Pointer == pointer);

    // The shape as this file would write it: names as its others are, "backOut" unless most start with a capital.
    public string ToJson(CurveShape shape)
    {
        var named = Entries.Where(entry => entry.Shape.Preset is not null).ToList();
        return shape.ToJson(capitalized: named.Count(entry => entry.Shape.Capitalized) > named.Count / 2);
    }

    // Puts json where the curve at pointer is. False when there's no such curve, or json isn't a curve.
    public bool Set(string pointer, string json)
    {
        if (Find(pointer) is not { } entry || CurveShape.Parse(json) is null)
        {
            return false;
        }

        if (entry.Text != json)
        {
            _bytes = [.. _bytes.AsSpan(0, entry.Start), .. Encoding.UTF8.GetBytes(json), .. _bytes.AsSpan(entry.End)];
            Scan();
        }

        return true;
    }

    public void Save()
    {
        File.WriteAllBytes(Path, _byteOrderMark ? [.. ByteOrderMark, .. _bytes] : _bytes);
        WrittenAt = File.GetLastWriteTimeUtc(Path);
    }

    // The tree says what's a curve and what's beside it; the spans say where its text is.
    private void Scan()
    {
        var entries = new List<CurveEntry>();
        Walk(JsonNode.Parse(_bytes, documentOptions: LenientJson.Options), "", [], Spans(), entries);
        Entries = entries;
    }

    // Where each value's text starts and ends, by pointer.
    private Dictionary<string, (int Start, int End)> Spans()
    {
        var spans = new Dictionary<string, (int, int)>();
        var open = new Stack<Level>();
        var reader = new Utf8JsonReader(_bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    open.Peek().Name = reader.GetString() ?? "";
                    break;
                case JsonTokenType.StartObject or JsonTokenType.StartArray:
                    open.Push(new Level(Child(open), reader.TokenType == JsonTokenType.StartArray, (int)reader.TokenStartIndex));
                    break;
                case JsonTokenType.EndObject or JsonTokenType.EndArray:
                    var closed = open.Pop();
                    spans[closed.Pointer] = (closed.Start, (int)reader.BytesConsumed);
                    break;
                default:
                    spans[Child(open)] = ((int)reader.TokenStartIndex, (int)reader.BytesConsumed);
                    break;
            }
        }

        return spans;
    }

    // The pointer of the value starting now inside the open object or array; an array counts its items as they come.
    private static string Child(Stack<Level> open) =>
        open.TryPeek(out var parent) ? parent.Pointer + "/" + (parent.IsArray ? (parent.Index++).ToString() : parent.Name) : "";

    private void Walk(JsonNode? node, string pointer, string[] names, Dictionary<string, (int Start, int End)> spans, List<CurveEntry> entries)
    {
        switch (node)
        {
            case JsonObject parent:
                foreach (var (key, value) in parent)
                {
                    string child = pointer + "/" + key;
                    if (_keys.Contains(key) && CurveShape.Parse(value) is { } shape && spans.TryGetValue(child, out var span))
                    {
                        entries.Add(new CurveEntry
                        {
                            Pointer = child,
                            Label = names.Length == 0 ? key : string.Join(" › ", names),
                            Detail = Details(parent),
                            Key = key,
                            Shape = shape,
                            Text = Encoding.UTF8.GetString(_bytes, span.Start, span.End - span.Start),
                            Start = span.Start,
                            End = span.End,
                        });
                    }
                    else
                    {
                        Walk(value, child, [.. names, key], spans, entries);
                    }
                }

                break;
            case JsonArray list:
                for (int i = 0; i < list.Count; i++)
                {
                    // An item goes by its id; one without is numbered after the array's name: "tracks 1".
                    string? id = list[i] is JsonObject item ? Name(item) : null;
                    string[] itemNames = id is not null ? [.. names, id]
                        : names.Length == 0 ? [$"#{i + 1}"]
                        : [.. names[..^1], $"{names[^1]} {i + 1}"];
                    Walk(list[i], pointer + "/" + i, itemNames, spans, entries);
                }

                break;
        }
    }

    private static string? Name(JsonObject item) =>
        new[] { item["id"], item["name"] }
            .Select(node => node is JsonValue value && value.TryGetValue(out string? name) ? name : null)
            .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name));

    private string Details(JsonObject parent) => string.Join(" · ", parent
        .Where(property => property.Value is JsonValue && !_keys.Contains(property.Key))
        .Take(MaxDetails)
        .Select(property => $"{property.Key} {(property.Value!.GetValueKind() == JsonValueKind.String ? property.Value.GetValue<string>() : property.Value.ToJsonString())}"));

    // An object or array the reader is inside.
    private sealed class Level(string pointer, bool isArray, int start)
    {
        public string Pointer { get; } = pointer;

        public bool IsArray { get; } = isArray;

        public int Start { get; } = start;

        public int Index { get; set; }

        public string Name { get; set; } = "";
    }
}
