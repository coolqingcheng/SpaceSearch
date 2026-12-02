namespace SpaceSearch.Core.Search;

/// <summary>
/// Scores a search candidate against the query.
/// Every space separated token of the query is matched on its own and may use a different
/// field, so "wx 音乐" finds "微信音乐": "wx" matches the initials and "音乐" matches the name.
/// </summary>
public static class SearchScorer
{
    /// <summary>Name of the title field. Only this field can be highlighted in the result list.</summary>
    public const string FieldName = "name";

    private const string FieldInitials = "initials";
    private const string FieldPinyin = "pinyin";
    private const string FieldKeywords = "keywords";
    private const string FieldPath = "path";

    /// <summary>The result of a comparison between a candidate and a query.</summary>
    public readonly record struct ScoredMatch(int Score, string Field, int[] Positions);

    /// <summary>Scores a candidate. The score is <see cref="FuzzyMatcher.NoMatch"/> when nothing matched.</summary>
    public static ScoredMatch Score(SearchCandidate candidate, string query)
    {
        var tokens = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return new ScoredMatch(0, string.Empty, []);
        }

        var total = 0;
        var bestTokenScore = FuzzyMatcher.NoMatch;
        var bestField = string.Empty;
        var positions = new List<int>();

        foreach (var token in tokens)
        {
            var match = MatchToken(candidate, token);
            if (match.Score == FuzzyMatcher.NoMatch)
            {
                return new ScoredMatch(FuzzyMatcher.NoMatch, string.Empty, []);
            }

            total += match.Score;

            if (match.Score > bestTokenScore)
            {
                bestTokenScore = match.Score;
                bestField = match.Field;
            }

            // Only the title can be highlighted, the other fields have a different layout.
            if (match.Field == FieldName)
            {
                positions.AddRange(match.Positions);
            }
        }

        return new ScoredMatch(total, bestField, positions.ToArray());
    }

    /// <summary>Matches a single query token against all fields of a candidate.</summary>
    public static ScoredMatch MatchToken(SearchCandidate candidate, string token)
    {
        var best = FuzzyMatcher.NoMatch;
        var field = string.Empty;
        var positions = Array.Empty<int>();

        void Consider(string? value, double weight, string name)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            var (score, found) = FuzzyMatcher.MatchToken(token, value);
            if (score == FuzzyMatcher.NoMatch)
            {
                return;
            }

            var scaled = (int)(score * weight);
            if (scaled > best)
            {
                best = scaled;
                field = name;
                positions = found;
            }
        }

        Consider(candidate.Name, 1.0, FieldName);
        Consider(candidate.Initials, 0.95, FieldInitials);
        Consider(candidate.FullPinyin, 0.90, FieldPinyin);

        // The remaining readings of polyphonic characters, for example "yinyue" for "音乐".
        for (var i = 1; i < candidate.PinyinVariants.Count; i++)
        {
            Consider(candidate.PinyinVariants[i].Initials, 0.86, FieldInitials);
            Consider(candidate.PinyinVariants[i].Full, 0.82, FieldPinyin);
        }

        Consider(candidate.Keywords, 0.55, FieldKeywords);
        Consider(candidate.Path, 0.45, FieldPath);

        return new ScoredMatch(best, field, positions);
    }
}
