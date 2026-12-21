namespace Super.Launcher;

// Fuzzy matching, as a search box does: every character of the query appears in the text in order, not necessarily next
// to each other ("dgf" finds "dig-fight"). The best alignment wins: characters that start a word or follow one another
// score more, so "dig" ranks "dig-fight" above "bridge-gate".
public static class FuzzyMatch
{
    private const int Hit = 1;
    private const int ExactCase = 1;
    private const int WordStart = 8;
    private const int TextStart = 4;
    private const int Consecutive = 6;
    private const int MaxGapPenalty = 4;

    public sealed record Result(int Score, IReadOnlyList<int> Positions);

    // The match of the query in the text, or null when some character is missing. An empty query matches everything.
    public static Result? Find(string query, string text)
    {
        if (query.Length == 0)
        {
            return new Result(0, []);
        }

        int n = query.Length;
        int m = text.Length;
        if (n > m)
        {
            return null;
        }

        const int None = int.MinValue;
        var best = new int[n, m];
        var from = new int[n, m];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < m; j++)
            {
                best[i, j] = None;
                if (char.ToLowerInvariant(query[i]) != char.ToLowerInvariant(text[j]))
                {
                    continue;
                }

                int gain = Hit + (query[i] == text[j] ? ExactCase : 0) + (StartsWord(text, j) ? WordStart : 0) + (j == 0 ? TextStart : 0);
                if (i == 0)
                {
                    best[i, j] = gain;
                    from[i, j] = -1;
                    continue;
                }

                int bestBefore = None;
                int bestFrom = -1;
                for (int k = 0; k < j; k++)
                {
                    if (best[i - 1, k] == None)
                    {
                        continue;
                    }

                    int value = best[i - 1, k] - (k == j - 1 ? -Consecutive : Math.Min(j - k - 1, MaxGapPenalty));
                    if (value > bestBefore)
                    {
                        bestBefore = value;
                        bestFrom = k;
                    }
                }

                if (bestFrom >= 0)
                {
                    best[i, j] = bestBefore + gain;
                    from[i, j] = bestFrom;
                }
            }
        }

        int end = -1;
        for (int j = 0; j < m; j++)
        {
            if (best[n - 1, j] != None && (end < 0 || best[n - 1, j] > best[n - 1, end]))
            {
                end = j;
            }
        }

        if (end < 0)
        {
            return null;
        }

        var positions = new int[n];
        int at = end;
        for (int i = n - 1; i >= 0; i--)
        {
            positions[i] = at;
            at = from[i, at];
        }

        return new Result(best[n - 1, end], positions);
    }

    // A character starts a word at the start of the text or after a separator, or where a lower case letter turns upper.
    private static bool StartsWord(string text, int index)
    {
        if (index == 0)
        {
            return true;
        }

        char before = text[index - 1];
        return !char.IsLetterOrDigit(before) || (char.IsLower(before) && char.IsUpper(text[index]));
    }
}
