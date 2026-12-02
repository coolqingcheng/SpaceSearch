using SpaceSearch.Core.Everything;

namespace SpaceSearch.Core.Pinyin;

/// <summary>A file or folder of the pinyin index.</summary>
public sealed record FileIndexMatch(string Path, string Name, string? Directory, bool IsFolder, int Score);

/// <summary>
/// A small index of the files and folders whose name contains Chinese characters.
/// It allows searching for "wx" and finding "微信.exe".
/// The index is built in the background from Everything and cached on disk.
/// </summary>
public sealed class FileIndex : IDisposable
{
    private const int PageSize = 5_000;

    /// <summary>Everything query that returns folders only.</summary>
    private const string FolderQuery = "folder:";

    /// <summary>Safety limit for the number of folders that are read.</summary>
    private const int MaxItems = 2_000_000;

    /// <summary>Number of pages after which the cache is written again.</summary>
    private const int SaveEveryPages = 20;
    private static readonly TimeSpan MaxCacheAge = TimeSpan.FromDays(2);

    private readonly EverythingClient _everything;
    private readonly string _cachePath;
    private readonly object _sync = new();

    private readonly List<Entry> _entries = [];
    private string[] _initialsKeys = [];
    private int[] _initialsStarts = [];
    private Entry[] _initialsValues = [];
    private string[] _pinyinKeys = [];
    private int[] _pinyinStarts = [];
    private Entry[] _pinyinValues = [];

    private bool _started;
    private bool _ready;
    private CancellationTokenSource? _cts;

    public FileIndex(EverythingClient? everything = null)
    {
        _everything = everything ?? new EverythingClient();
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SpaceSearch");

        Directory.CreateDirectory(directory);
        _cachePath = Path.Combine(directory, "fileindex.bin");
    }

    /// <summary>True when the index contains entries.</summary>
    public bool IsReady
    {
        get
        {
            lock (_sync)
            {
                return _ready;
            }
        }
    }

    /// <summary>Number of indexed entries.</summary>
    public int Count
    {
        get
        {
            lock (_sync)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>Starts the background build of the index.</summary>
    public void EnsureStarted()
    {
        lock (_sync)
        {
            if (_started)
            {
                return;
            }

            _started = true;
        }

        _cts = new CancellationTokenSource();
        _ = Task.Run(() => BuildAsync(_cts.Token));
    }

    /// <summary>Searches the index for the given (pinyin) query.</summary>
    public IReadOnlyList<FileIndexMatch> Search(string query)
    {
        var tokens = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return [];
        }

        var results = new Dictionary<string, FileIndexMatch>(StringComparer.OrdinalIgnoreCase);

        foreach (var token in tokens)
        {
            foreach (var entry in Lookup(_initialsKeys, _initialsStarts, _initialsValues, token))
            {
                AddMatch(results, entry, token, isInitials: true);
            }

            foreach (var entry in Lookup(_pinyinKeys, _pinyinStarts, _pinyinValues, token))
            {
                AddMatch(results, entry, token, isInitials: false);
            }
        }

        return results.Values.OrderByDescending(r => r.Score).Take(30).ToList();
    }

    private void AddMatch(Dictionary<string, FileIndexMatch> results, Entry entry, string token, bool isInitials)
    {
        var score = isInitials ? 400 : 320;

        var exact = false;
        var prefix = false;
        foreach (var variant in entry.Variants)
        {
            if (variant.Initials.Equals(token, StringComparison.OrdinalIgnoreCase) ||
                variant.Full.Equals(token, StringComparison.OrdinalIgnoreCase))
            {
                exact = true;
                break;
            }

            if (variant.Initials.StartsWith(token, StringComparison.OrdinalIgnoreCase) ||
                variant.Full.StartsWith(token, StringComparison.OrdinalIgnoreCase))
            {
                prefix = true;
            }
        }

        if (exact)
        {
            score += 120;
        }
        else if (prefix)
        {
            score += 60;
        }

        if (results.TryGetValue(entry.Path, out var existing))
        {
            if (score > existing.Score)
            {
                results[entry.Path] = existing with { Score = score };
            }

            return;
        }

        results[entry.Path] = new FileIndexMatch(
            entry.Path,
            entry.Name,
            entry.Directory,
            entry.IsFolder,
            score);
    }

    private static IEnumerable<Entry> Lookup(string[] keys, int[] starts, Entry[] values, string token)
    {
        if (keys.Length == 0)
        {
            yield break;
        }

        var index = Array.BinarySearch(keys, token, StringComparer.OrdinalIgnoreCase);
        if (index < 0)
        {
            index = ~index;
        }
        else
        {
            // Walk to the beginning of the range with the same key.
            while (index > 0 && string.Equals(keys[index - 1], keys[index], StringComparison.OrdinalIgnoreCase))
            {
                index--;
            }
        }

        while (index < keys.Length && keys[index].StartsWith(token, StringComparison.OrdinalIgnoreCase))
        {
            for (var i = starts[index]; i < starts[index + 1]; i++)
            {
                yield return values[i];
            }

            index++;
        }
    }

    private async Task BuildAsync(CancellationToken cancellationToken)
    {
        try
        {
            var entries = new List<Entry>();

            if (!TryLoadCache(entries))
            {
                var offset = 0;
                var pages = 0;

                while (offset < MaxItems)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var page = await _everything.PageAsync(FolderQuery, offset, PageSize, cancellationToken).ConfigureAwait(false);
                    if (page.Count == 0)
                    {
                        break;
                    }

                    foreach (var item in page)
                    {
                        if (!ContainsCjk(item.Name))
                        {
                            continue;
                        }

                        var variants = PinyinTable.Default.GetVariants(item.Name);
                        if (variants.Count == 0)
                        {
                            continue;
                        }

                        entries.Add(new Entry(
                            item.FullPath,
                            item.Name,
                            Path.GetDirectoryName(item.FullPath),
                            item.IsFolder,
                            variants));
                    }

                    if (page.Count < PageSize)
                    {
                        break;
                    }

                    offset += PageSize;
                    pages++;

                    // Write the cache from time to time, an interrupted build is not lost.
                    if (pages % SaveEveryPages == 0)
                    {
                        SaveCache(entries);
                    }
                }

                SaveCache(entries);
            }

            lock (_sync)
            {
                _entries.Clear();
                _entries.AddRange(entries);
                BuildLookup();
                _ready = true;
            }
        }
        catch (OperationCanceledException)
        {
            // The index build was cancelled.
        }
        catch (Exception)
        {
            // The index is optional, the launcher works without it.
        }
    }

    private void BuildLookup()
    {
        var initials = new List<KeyValuePair<string, Entry>>();
        var pinyin = new List<KeyValuePair<string, Entry>>();

        foreach (var entry in _entries)
        {
            foreach (var variant in entry.Variants)
            {
                if (variant.Initials.Length > 0)
                {
                    initials.Add(new KeyValuePair<string, Entry>(variant.Initials, entry));
                }

                if (variant.Full.Length > 0)
                {
                    pinyin.Add(new KeyValuePair<string, Entry>(variant.Full, entry));
                }
            }
        }

        initials.Sort(static (a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));
        pinyin.Sort(static (a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));

        _initialsKeys = initials.Select(pair => pair.Key).ToArray();
        _initialsValues = initials.Select(pair => pair.Value).ToArray();
        _initialsStarts = BuildStarts(_initialsKeys);

        _pinyinKeys = pinyin.Select(pair => pair.Key).ToArray();
        _pinyinValues = pinyin.Select(pair => pair.Value).ToArray();
        _pinyinStarts = BuildStarts(_pinyinKeys);
    }

    private static int[] BuildStarts(string[] keys)
    {
        var starts = new int[keys.Length + 1];
        for (var i = 0; i < keys.Length; i++)
        {
            starts[i] = i;
        }

        starts[keys.Length] = keys.Length;
        return starts;
    }

    private static bool ContainsCjk(string text)
    {
        foreach (var c in text)
        {
            if (c >= 0x4E00 && c <= 0x9FFF)
            {
                return true;
            }
        }

        return false;
    }

    private bool TryLoadCache(List<Entry> entries)
    {
        try
        {
            if (!File.Exists(_cachePath))
            {
                return false;
            }

            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(_cachePath) > MaxCacheAge)
            {
                return false;
            }

            using var stream = File.OpenRead(_cachePath);
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8);

            var magic = reader.ReadInt32();
            if (magic != CacheMagic)
            {
                return false;
            }

            var count = reader.ReadInt32();
            for (var i = 0; i < count; i++)
            {
                var path = reader.ReadString();
                var name = reader.ReadString();
                var directory = reader.ReadString();
                var isFolder = reader.ReadBoolean();

                var variantCount = reader.ReadInt32();
                var variants = new PinyinVariant[variantCount];
                for (var j = 0; j < variantCount; j++)
                {
                    variants[j] = new PinyinVariant(reader.ReadString(), reader.ReadString());
                }

                entries.Add(new Entry(path, name, directory, isFolder, variants));
            }

            return entries.Count > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void SaveCache(List<Entry> entries)
    {
        try
        {
            var temporary = _cachePath + ".tmp";
            using (var stream = File.Create(temporary))
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8))
            {
                writer.Write(CacheMagic);
                writer.Write(entries.Count);
                foreach (var entry in entries)
                {
                    writer.Write(entry.Path);
                    writer.Write(entry.Name);
                    writer.Write(entry.Directory ?? string.Empty);
                    writer.Write(entry.IsFolder);
                    writer.Write(entry.Variants.Count);
                    foreach (var variant in entry.Variants)
                    {
                        writer.Write(variant.Full);
                        writer.Write(variant.Initials);
                    }
                }
            }

            File.Move(temporary, _cachePath, overwrite: true);
        }
        catch (Exception)
        {
            // The cache is optional.
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    /// <summary>Magic number of the cache file, bumped whenever the format changes.</summary>
    private const int CacheMagic = 0x53504659;

    private sealed record Entry(
        string Path,
        string Name,
        string? Directory,
        bool IsFolder,
        IReadOnlyList<PinyinVariant> Variants);
}
