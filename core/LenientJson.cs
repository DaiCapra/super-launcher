using System.Text.Json;

namespace Super.Launcher;

// How the game's hand-edited JSON files are read: comments and trailing commas are fine.
internal static class LenientJson
{
    public static readonly JsonDocumentOptions Options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static readonly JsonReaderOptions ReaderOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
}
