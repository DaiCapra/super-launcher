using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Super.Launcher;

// What a value in a hand-edited JSON file is. A missing value, or one of another kind, isn't any of these.
internal static class JsonNodeExtensions
{
    public static string? AsText(this JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    public static bool IsTrue(this JsonNode? node) => node is JsonValue value && value.TryGetValue(out bool on) && on;

    public static bool IsNumber([NotNullWhen(true)] this JsonNode? node) => node?.GetValueKind() == JsonValueKind.Number;
}
