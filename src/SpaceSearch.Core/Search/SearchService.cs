using SpaceSearch.Core.Apps;
using SpaceSearch.Core.Everything;
using SpaceSearch.Core.Pinyin;
using SpaceSearch.Core.Recent;

namespace SpaceSearch.Core.Search;

/// <summary>
/// Combines the application catalog, the Everything file index and the recent
/// documents into a single ranked result list.
/// </summary>
public sealed class SearchService : IDisposable
{
    private const int MaxApps = 10;
    private const int MaxFiles = 20;
    private const int MaxRecent = 8;

    private readonly AppCatalog _catalog = new();
    private readonly EverythingClient _everything = new();
    private readonly RecentFiles _recent = new();
    private readonly FileIndex _fileIndex;

    public SearchService()
    {
        _fileIndex = new FileIndex(_everything);
    }

    /// <summary>True when the Everything SDK could be loaded.</summary>
    public bool IsEverythingAvailable => _everything.IsAvailable;

    /// <summary>True when a running Everything instance answered the last request.</summary>
    public bool IsEverythingRunning => _everything.IsEverythingRunning;

    /// <summary>True when Everything is installed locally and can be launched on demand.</summary>
    public bool CanLaunchEverything => EverythingLauncher.FindExecutable() is not null;

    /// <summary>
    /// Asks the running Everything instance whether it is available. The result is
    /// also cached in <see cref="IsEverythingRunning"/>.
    /// </summary>
    public Task<bool> ProbeEverythingAsync(CancellationToken cancellationToken = default) =>
        _everything.ProbeAsync(cancellationToken);

    /// <summary>
    /// Starts Everything silently in the background and waits briefly until its IPC responds.
    /// </summary>
    public async Task<bool> StartEverythingAndWaitAsync(CancellationToken cancellationToken = default)
    {
        if (await ProbeEverythingAsync(cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        if (!EverythingLauncher.TryStart(out _))
        {
            return false;
        }

        for (var attempt = 0; attempt < 10; attempt++)
        {
            await Task.Delay(350, cancellationToken).ConfigureAwait(false);
            if (await ProbeEverythingAsync(cancellationToken).ConfigureAwait(false))
            {
                _fileIndex.EnsureStarted();
                return true;
            }
        }

        return false;
    }

    /// <summary>The recent documents.</summary>
    public RecentFiles Recent => _recent;

    /// <summary>Starts a background refresh of the application catalog.</summary>
    public Task RefreshAsync(CancellationToken cancellationToken = default) => _catalog.RefreshAsync(cancellationToken);

    /// <summary>Starts the background build of the pinyin file index.</summary>
    public void StartBackgroundIndex() => _fileIndex.EnsureStarted();

    /// <summary>Searches applications, files and recent documents.</summary>
    public async Task<IReadOnlyList<SearchSection>> SearchAsync(string query, bool includeFiles = true, bool includeRecent = true, CancellationToken cancellationToken = default)
    {
        var trimmed = query.Trim();

        if (trimmed.Length == 0)
        {
            return BuildSuggestions(includeRecent);
        }

        var sections = new List<SearchSection>();

        var apps = SearchApplications(trimmed);
        if (apps.Count > 0)
        {
            sections.Add(new SearchSection("应用程序", apps, SearchSectionKind.Applications));
        }

        var files = includeFiles ? await SearchFilesAsync(trimmed, cancellationToken).ConfigureAwait(false) : [];
        if (files.Count > 0)
        {
            sections.Add(new SearchSection("文件", files, SearchSectionKind.Files));
        }

        var recent = includeRecent ? SearchRecent(trimmed) : [];
        if (recent.Count > 0)
        {
            sections.Add(new SearchSection("最近使用", recent, SearchSectionKind.Recent));
        }

        return sections;
    }

    /// <summary>The suggestions that are shown when nothing was typed yet.</summary>
    private IReadOnlyList<SearchSection> BuildSuggestions(bool includeRecent)
    {
        var sections = new List<SearchSection>();

        var used = _catalog.Entries
            .Select(entry => (Entry: entry, Count: _recent.Usage.CountOf(entry.Target)))
            .Where(item => item.Count > 0)
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .Select(item => new SearchResult(
                new SearchCandidate(new SearchItem
                {
                    Title = item.Entry.Name,
                    Subtitle = item.Entry.Description ?? item.Entry.Target,
                    IconPath = item.Entry.IconPath,
                    Target = item.Entry.Target,
                    Kind = SearchItemKind.Application,
                }),
                1000 + item.Count,
                "usage",
                []))
            .ToList();

        if (used.Count > 0)
        {
            sections.Add(new SearchSection("常用", used, SearchSectionKind.Frequent));
        }

        if (includeRecent)
        {
            var recent = _recent.Entries
                .Take(MaxRecent)
                .Select(entry => new SearchResult(
                    new SearchCandidate(new SearchItem
                    {
                        Title = entry.Name,
                        Subtitle = entry.Directory,
                        IconPath = entry.Path,
                        Target = entry.Path,
                        Kind = SearchItemKind.Recent,
                    }),
                    500,
                    "recent",
                    []))
                .ToList();

            if (recent.Count > 0)
            {
                sections.Add(new SearchSection("最近使用", recent, SearchSectionKind.Recent));
            }
        }

        return sections;
    }

    private IReadOnlyList<SearchResult> SearchApplications(string query)
    {
        var entries = _catalog.Entries;
        if (entries.Count == 0)
        {
            return [];
        }

        var results = new List<SearchResult>();

        foreach (var entry in entries)
        {
            var item = new SearchItem
            {
                Title = entry.Name,
                Subtitle = entry.Description ?? entry.Target,
                IconPath = entry.IconPath,
                Target = entry.Target,
                Kind = SearchItemKind.Application,
                Keywords = BuildAppKeywords(entry),
            };

            var candidate = new SearchCandidate(item);
            var scored = Score(candidate, query);
            if (scored.Score == FuzzyMatcher.NoMatch)
            {
                continue;
            }

            // Programs that are used often are shown earlier.
            var bonus = Math.Min(_recent.Usage.CountOf(entry.Target), 20) * 4;

            results.Add(new SearchResult(candidate, scored.Score + bonus, scored.Field, scored.Positions));
        }

        return results
            .OrderByDescending(r => r.Score)
            .Take(MaxApps)
            .ToList();
    }

    private async Task<IReadOnlyList<SearchResult>> SearchFilesAsync(string query, CancellationToken cancellationToken)
    {
        var results = new List<SearchResult>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Everything matches the raw text very well, the local matcher only re-ranks.
        var entries = await _everything.SearchAsync(query, 200, cancellationToken).ConfigureAwait(false);

        var index = 0;
        foreach (var entry in entries)
        {
            var item = new SearchItem
            {
                Title = entry.Name,
                Subtitle = Path.GetDirectoryName(entry.FullPath),
                IconPath = entry.FullPath,
                Target = entry.FullPath,
                Kind = entry.IsFolder ? SearchItemKind.Folder : SearchItemKind.File,
            };

            if (!seen.Add(entry.FullPath))
            {
                continue;
            }

            var candidate = new SearchCandidate(item);
            var scored = Score(candidate, query);
            var score = scored.Score;
            var field = scored.Field;
            var positions = scored.Positions;

            if (score == FuzzyMatcher.NoMatch)
            {
                // Everything found it but our matcher does not understand the text
                // (operators such as "ext:" or a path fragment); keep it with a low score.
                score = 1 + Math.Max(0, 200 - index) / 100;
                field = "everything";
                positions = [];
            }

            results.Add(new SearchResult(candidate, score, field, positions));
            index++;
        }

        // Folders whose Chinese name matches the pinyin of the query.
        foreach (var match in _fileIndex.Search(query))
        {
            if (!seen.Add(match.Path))
            {
                continue;
            }

            var item = new SearchItem
            {
                Title = match.Name,
                Subtitle = match.Directory,
                IconPath = match.Path,
                Target = match.Path,
                Kind = match.IsFolder ? SearchItemKind.Folder : SearchItemKind.File,
            };

            var candidate = new SearchCandidate(item);
            results.Add(new SearchResult(candidate, match.Score, "pinyin", []));
        }

        return results
            .OrderByDescending(r => r.Score)
            .Take(MaxFiles)
            .ToList();
    }

    private IReadOnlyList<SearchResult> SearchRecent(string query)
    {
        var entries = _recent.Entries;
        if (entries.Count == 0)
        {
            return [];
        }

        var results = new List<SearchResult>();

        foreach (var entry in entries)
        {
            var item = new SearchItem
            {
                Title = entry.Name,
                Subtitle = entry.Directory,
                IconPath = entry.Path,
                Target = entry.Path,
                Kind = SearchItemKind.Recent,
            };

            var candidate = new SearchCandidate(item);
            var scored = Score(candidate, query);
            if (scored.Score == FuzzyMatcher.NoMatch)
            {
                continue;
            }

            results.Add(new SearchResult(candidate, scored.Score, scored.Field, scored.Positions));
        }

        return results
            .OrderByDescending(r => r.Score)
            .Take(MaxRecent)
            .ToList();
    }

    private static string? BuildAppKeywords(AppEntry entry)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(entry.Publisher))
        {
            parts.Add(entry.Publisher);
        }

        if (!string.IsNullOrWhiteSpace(entry.Description))
        {
            parts.Add(entry.Description);
        }

        parts.Add(entry.Target);

        return string.Join(' ', parts);
    }

    private static SearchScorer.ScoredMatch Score(SearchCandidate candidate, string query) => SearchScorer.Score(candidate, query);

    public void Dispose()
    {
        _everything.Dispose();
        _fileIndex.Dispose();
    }
}
