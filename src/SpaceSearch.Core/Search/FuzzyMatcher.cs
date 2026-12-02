using System.Text;

namespace SpaceSearch.Core.Search;

/// <summary>
/// Fuzzy matcher used for every searchable item.
/// Supports subsequence matching ("wsn" matches "WebStorm"), camel case abbreviations,
/// word-boundary bonuses and pinyin initials / full pinyin through <see cref="SearchCandidate"/>.
/// </summary>
public static class FuzzyMatcher
{
    public const int NoMatch = int.MinValue;

    private const int MatchScore = 16;
    private const int ConsecutiveBonus = 20;
    private const int BoundaryScore = 24;
    private const int StartBonus = 30;
    private const int SubstringBonus = 40;
    private const int PrefixBonus = 60;
    private const int MaxGapPenalty = 12;

    /// <summary>The result of a fuzzy match.</summary>
    public readonly record struct MatchResult(int Score, int[] Positions)
    {
        public bool Found => Score != NoMatch;
    }

    /// <summary>
    /// Matches a whole query (may contain several space separated tokens) against a candidate string.
    /// Every token has to match, the total score is the sum of the best per-token scores.
    /// </summary>
    public static MatchResult Match(string query, string candidate)
    {
        if (string.IsNullOrWhiteSpace(query) || string.IsNullOrEmpty(candidate))
        {
            return new MatchResult(NoMatch, []);
        }

        var tokens = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return new MatchResult(NoMatch, []);
        }

        var total = 0;
        var positions = new List<int>();
        foreach (var token in tokens)
        {
            var (score, tokenPositions) = MatchToken(token, candidate);
            if (score == NoMatch)
            {
                return new MatchResult(NoMatch, []);
            }

            total += score;
            positions.AddRange(tokenPositions);
        }

        return new MatchResult(total, positions.ToArray());
    }

    /// <summary>Matches a single token against a candidate string.</summary>
    public static (int Score, int[] Positions) MatchToken(string token, string candidate)
    {
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(candidate))
        {
            return (NoMatch, []);
        }

        var q = token.ToLowerInvariant();
        var c = candidate.ToLowerInvariant();

        var m = q.Length;
        var n = c.Length;
        if (m > n)
        {
            return (NoMatch, []);
        }

        // Fast path: the whole token is a prefix of the candidate.
        if (c.StartsWith(q, StringComparison.Ordinal))
        {
            return (MatchScore * m + PrefixBonus + StartBonus, Sequential(0, m));
        }

        var previous = new int[n];
        var previousFrom = new int[n];
        var current = new int[n];
        var currentFrom = new int[n];

        for (var j = 0; j < n; j++)
        {
            previous[j] = c[j] == q[0] ? MatchScore + GetBoundaryScore(c, j) + (j == 0 ? StartBonus : 0) : NoMatch;
            previousFrom[j] = -1;
        }

        for (var i = 1; i < m; i++)
        {
            for (var j = 0; j < n; j++)
            {
                current[j] = NoMatch;
                currentFrom[j] = -1;
            }

            for (var j = i; j < n; j++)
            {
                if (c[j] != q[i])
                {
                    continue;
                }

                var best = NoMatch;
                var bestFrom = -1;
                for (var k = i - 1; k < j; k++)
                {
                    if (previous[k] == NoMatch)
                    {
                        continue;
                    }

                    var gap = j - k - 1;
                    var score = previous[k] + MatchScore + GetBoundaryScore(c, j);
                    if (gap == 0)
                    {
                        score += ConsecutiveBonus;
                    }
                    else if (gap < MaxGapPenalty)
                    {
                        score -= gap;
                    }

                    if (score > best)
                    {
                        best = score;
                        bestFrom = k;
                    }
                }

                current[j] = best;
                currentFrom[j] = bestFrom;
            }

            (previous, current) = (current, previous);
            (previousFrom, currentFrom) = (currentFrom, previousFrom);
        }

        var bestScore = NoMatch;
        var bestEnd = -1;
        for (var j = m - 1; j < n; j++)
        {
            if (previous[j] > bestScore)
            {
                bestScore = previous[j];
                bestEnd = j;
            }
        }

        if (bestScore == NoMatch)
        {
            return (NoMatch, []);
        }

        // Reward candidates that contain the token as a contiguous substring.
        var substringIndex = c.IndexOf(q, StringComparison.Ordinal);
        if (substringIndex >= 0)
        {
            bestScore += SubstringBonus;
        }

        // Reconstruct the matched positions.
        var chain = new List<int>(m);
        var end = bestEnd;
        for (var i = m - 1; i >= 0; i--)
        {
            chain.Add(end);
            end = previousFrom[end];
            if (end < 0)
            {
                break;
            }
        }

        chain.Reverse();
        return (bestScore, chain.ToArray());
    }

    private static int GetBoundaryScore(string candidate, int index)
    {
        if (index == 0)
        {
            return BoundaryScore;
        }

        var previous = candidate[index - 1];
        var current = candidate[index];

        if (previous is ' ' or '.' or '-' or '_' or '/' or '\\' or ':' or '(' or ')' or '[' or ']' or ',' or '@' or '#' or '\t')
        {
            return BoundaryScore;
        }

        // camelCase / PascalCase boundary
        if (char.IsLower(previous) && char.IsUpper(current))
        {
            return BoundaryScore;
        }

        return 0;
    }

    private static int[] Sequential(int start, int count)
    {
        var result = new int[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = start + i;
        }

        return result;
    }
}


