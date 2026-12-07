using System.Text.Json.Nodes;

namespace Super.Launcher;

// A file of overrides on top of a truth file, as Sparrow's Dev settings: the game takes a field from it only when its
// path is in "overriddenPaths" (pinned) and "enabled" is true. Setting a field to a value unlike truth's pins it, and
// setting it back to truth's unpins it. Unpinned fields follow truth (SyncUnpinned).
// Ignored paths (the file's "kind", say) are never synced or pinned.
public sealed class OverrideDocument(SettingsDocument overrides, SettingsDocument truth, Func<string, bool>? ignored = null)
{
    private readonly Func<string, bool> _ignored = ignored ?? (_ => false);

    public const string EnabledKey = "enabled";
    public const string PinnedKey = "overriddenPaths";

    public SettingsDocument Overrides { get; } = overrides;

    public SettingsDocument Truth { get; } = truth;

    public static bool IsBookkeeping(string path) => path is EnabledKey or PinnedKey;

    public bool Enabled
    {
        get => Overrides.Get(EnabledKey) is JsonValue value && value.TryGetValue(out bool enabled) && enabled;
        set => Overrides.Set(EnabledKey, JsonValue.Create(value));
    }

    public IReadOnlyList<string> Pinned => [.. PinnedList.Select(Text).OfType<string>()];

    public bool IsPinned(string path) => PinnedList.Any(item => Text(item) == path);

    // The value the game gets: the override's when pinned, truth's otherwise.
    public JsonNode? Get(string path) => IsPinned(path) ? Overrides.Get(path) : Truth.Get(path);

    public void Set(string path, JsonNode? value)
    {
        Overrides.Set(path, value);
        SetPinned(path, !JsonNode.DeepEquals(value, Truth.Get(path)));
    }

    public void Reset(string path)
    {
        Overrides.Set(path, Truth.Get(path));
        SetPinned(path, false);
    }

    // Every field back to truth's, keeping "enabled" and the override file's other keys that truth hasn't (its "kind").
    public void ResetAll()
    {
        var root = (JsonObject)Truth.Root.DeepClone();
        foreach (var (key, value) in Overrides.Root)
        {
            if (key == PinnedKey)
            {
                continue;
            }

            if (key == EnabledKey || !root.ContainsKey(key) || _ignored(key))
            {
                root[key] = value?.DeepClone();
            }
        }

        root[PinnedKey] = new JsonArray();
        Overrides.Replace(root);
    }

    // Copies truth's value into every unpinned field that differs, so the file shows what the game gets. True when it
    // changed anything.
    public bool SyncUnpinned()
    {
        bool changed = false;
        foreach (string path in SettingsDocument.Leaves(Truth.Root))
        {
            if (!IsBookkeeping(path) && !_ignored(path) && !IsPinned(path))
            {
                changed |= Overrides.Set(path, Truth.Get(path));
            }
        }

        return changed;
    }

    // A new override file: truth's values, nothing pinned, enabled.
    public static SettingsDocument CreateFrom(SettingsDocument truth, string path)
    {
        var document = SettingsDocument.Parse(path, truth.Text());
        document.Root[EnabledKey] = true;
        document.Root[PinnedKey] = new JsonArray();
        document.MarkDirty();
        return document;
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private JsonArray PinnedList
    {
        get
        {
            if (Overrides.Root[PinnedKey] is not JsonArray list)
            {
                list = [];
                Overrides.Root[PinnedKey] = list;
            }

            return list;
        }
    }

    private void SetPinned(string path, bool pinned)
    {
        var list = PinnedList;
        var item = list.FirstOrDefault(node => Text(node) == path);
        if (pinned && item is null)
        {
            list.Add(path);
            Overrides.MarkDirty();
        }
        else if (!pinned && item is not null)
        {
            list.Remove(item);
            Overrides.MarkDirty();
        }
    }
}
