using SpaceSearch.Core.Pinyin;

namespace SpaceSearch.Core.Search;

/// <summary>The kind of a search result.</summary>
public enum SearchItemKind
{
    Application,
    File,
    Folder,
    Recent,
}

/// <summary>A single searchable item.</summary>
public sealed record SearchItem
{
    public required string Title { get; init; }

    public string? Subtitle { get; init; }

    /// <summary>Path of the executable / shortcut used for the icon.</summary>
    public string? IconPath { get; init; }

    /// <summary>Path that is opened when the item is activated.</summary>
    public string? Target { get; init; }

    public SearchItemKind Kind { get; init; }

    /// <summary>Extra keywords that take part in the fuzzy match.</summary>
    public string? Keywords { get; init; }

    /// <summary>How often the item was launched before (used as a ranking bonus).</summary>
    public int UsageCount { get; init; }
}

/// <summary>
/// A search item together with the pre-computed strings that take part in the fuzzy match.
/// </summary>
public sealed class SearchCandidate
{
    public SearchCandidate(SearchItem item, PinyinTable? pinyin = null)
    {
        Item = item;
        Name = item.Title.ToLowerInvariant();

        var table = pinyin ?? PinyinTable.Default;
        PinyinVariants = table.GetVariants(item.Title);
        Initials = PinyinVariants.Count > 0 ? PinyinVariants[0].Initials : string.Empty;
        FullPinyin = PinyinVariants.Count > 0 ? PinyinVariants[0].Full : string.Empty;

        Path = (item.Target ?? item.Subtitle ?? string.Empty).ToLowerInvariant();
        Keywords = item.Keywords?.ToLowerInvariant();
    }

    public SearchItem Item { get; }

    /// <summary>Lower cased title.</summary>
    public string Name { get; }

    /// <summary>Pinyin initials of the title, e.g. "wx" for "微信".</summary>
    public string Initials { get; }

    /// <summary>Full pinyin of the title, e.g. "weixin" for "微信".</summary>
    public string FullPinyin { get; }

    /// <summary>
    /// Every pinyin spelling of the title. Polyphonic characters contribute more than one
    /// entry, so "音乐" is both "yinle" and "yinyue".
    /// </summary>
    public IReadOnlyList<PinyinVariant> PinyinVariants { get; }

    /// <summary>Lower cased path / subtitle.</summary>
    public string Path { get; }

    /// <summary>Lower cased extra keywords.</summary>
    public string? Keywords { get; }
}

/// <summary>A scored search result.</summary>
public sealed record SearchResult(SearchCandidate Candidate, int Score, string MatchedField, int[] Positions);

/// <summary>Semantic category of a result section.</summary>
public enum SearchSectionKind
{
    Applications,
    Files,
    Frequent,
    Recent,
}

/// <summary>A group of results shown under a heading.</summary>
public sealed record SearchSection(string Title, IReadOnlyList<SearchResult> Results, SearchSectionKind Kind = SearchSectionKind.Applications);

