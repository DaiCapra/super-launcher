namespace Super.Launcher;

// How well a recording matches the search, and which characters of its id did.
internal sealed record RecordingMatch(int Score, IReadOnlyList<int> Positions)
{
    // The entry's match for the query, or null when it doesn't match. Each word of the query has to match the id, the group
    // or the kind; the id counts most, and its matched characters are what the row highlights.
    public static RecordingMatch? Find(string query, RecordingEntry entry)
    {
        int total = 0;
        var positions = new SortedSet<int>();
        foreach (string term in query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var byId = FuzzyMatch.Find(term, entry.Id);
            int?[] scores = [byId?.Score + 3, FuzzyMatch.Find(term, entry.Group)?.Score, FuzzyMatch.Find(term, entry.Kind)?.Score];
            if (scores.Max() is not { } best)
            {
                return null;
            }

            total += best;
            positions.UnionWith(byId?.Positions ?? []);
        }

        return new RecordingMatch(total, [.. positions]);
    }
}
