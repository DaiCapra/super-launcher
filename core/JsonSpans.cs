using System.Text.Json;

namespace Super.Launcher;

// Where each value's text starts and ends in a JSON file's bytes, by pointer: keys and array indices, each after a '/'.
internal static class JsonSpans
{
    public static Dictionary<string, (int Start, int End)> Find(byte[] json)
    {
        var spans = new Dictionary<string, (int, int)>();
        var open = new Stack<Level>();
        var reader = new Utf8JsonReader(json, LenientJson.ReaderOptions);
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
