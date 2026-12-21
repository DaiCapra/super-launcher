using System.Text.Json;

namespace Super.Launcher;

public enum RecordingStatus
{
    NotRun,
    Passed,
    Failed,
}

// One recording in the script's list.
public sealed record RecordingEntry(
    string Id,
    string Kind,
    string Group,
    RecordingStatus Status,
    string Message,
    DateTimeOffset? Finished,
    double? Seconds,
    string? Path)
{
    // The array `<script> -List -Json` prints. Text before the first '[' (a banner) is ignored; entries without an id are skipped.
    public static IReadOnlyList<RecordingEntry> ParseList(string text)
    {
        int start = text.IndexOf('[');
        if (start < 0)
        {
            return [];
        }

        using var document = JsonDocument.Parse(text[start..], new JsonDocumentOptions { AllowTrailingCommas = true });
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var entries = new List<RecordingEntry>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || Text(item, "id") is not { Length: > 0 } id)
            {
                continue;
            }

            DateTimeOffset? finished = Text(item, "finished") is { } time
                && DateTimeOffset.TryParse(time, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var parsed)
                ? parsed
                : null;
            double? seconds = item.TryGetProperty("seconds", out var number) && number.ValueKind == JsonValueKind.Number ? number.GetDouble() : null;
            var status = Text(item, "status")?.ToLowerInvariant() switch
            {
                "passed" => RecordingStatus.Passed,
                "failed" => RecordingStatus.Failed,
                _ => RecordingStatus.NotRun,
            };
            entries.Add(new RecordingEntry(id, Text(item, "kind") ?? "", Text(item, "group") ?? "", status, Text(item, "message") ?? "", finished, seconds, Text(item, "path")));
        }

        return entries;
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
