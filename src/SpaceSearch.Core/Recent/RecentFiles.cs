using System.Text;
using SpaceSearch.Core.Native;

namespace SpaceSearch.Core.Recent;

/// <summary>A file that was opened recently.</summary>
public sealed record RecentEntry(string Path, string Name, string? Directory, DateTime ModifiedUtc);

/// <summary>Snapshot of recent history & hidden system recent paths for undo support.</summary>
public sealed record RecentHistorySnapshot(IReadOnlyList<string> HistoryLines, IReadOnlyList<string> IgnoredPaths);

/// <summary>
/// Collects recently used files from the Windows "recent" folder and from the
/// own launch history of the launcher.
/// </summary>
public sealed class RecentFiles
{
    private const int MaxHistoryEntries = 200;

    private readonly string _historyPath;
    private readonly string _ignoredPath;
    private readonly object _sync = new();
    private readonly UsageTracker _usage = new();

    private List<RecentEntry> _entries = [];
    private HashSet<string> _ignored;
    private DateTime _refreshedUtc = DateTime.MinValue;

    public RecentFiles()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceSearch");

        Directory.CreateDirectory(directory);
        _historyPath = Path.Combine(directory, "history.txt");
        _ignoredPath = Path.Combine(directory, "ignored_recent.txt");
        _ignored = LoadLinesSet(_ignoredPath);
    }

    /// <summary>The usage statistics of the launcher.</summary>
    public UsageTracker Usage => _usage;

    /// <summary>The known recent entries.</summary>
    public IReadOnlyList<RecentEntry> Entries
    {
        get
        {
            lock (_sync)
            {
                if (_entries.Count == 0 && _refreshedUtc == DateTime.MinValue
                    || DateTime.UtcNow - _refreshedUtc > TimeSpan.FromMinutes(10))
                {
                    RefreshCore();
                }

                return _entries;
            }
        }
    }

    /// <summary>Records that a file or program was started.</summary>
    public void Record(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _usage.Increment(path);

        lock (_sync)
        {
            if (_ignored.Remove(path))
            {
                SaveLines(_ignoredPath, _ignored);
            }

            var lines = ReadHistoryList();
            lines.RemoveAll(line => string.Equals(line, path, StringComparison.OrdinalIgnoreCase));
            lines.Insert(0, path);

            if (lines.Count > MaxHistoryEntries)
            {
                lines.RemoveRange(MaxHistoryEntries, lines.Count - MaxHistoryEntries);
            }

            SaveLines(_historyPath, lines);
            _refreshedUtc = DateTime.MinValue;
        }
    }

    /// <summary>Removes a single item from recent files and returns a snapshot for undo.</summary>
    public RecentHistorySnapshot Remove(string? path)
    {
        lock (_sync)
        {
            var snapshot = CaptureSnapshotLocked();
            if (string.IsNullOrWhiteSpace(path))
            {
                return snapshot;
            }

            var lines = ReadHistoryList();
            lines.RemoveAll(line => string.Equals(line, path, StringComparison.OrdinalIgnoreCase));
            SaveLines(_historyPath, lines);

            // Also suppress it if it comes from the Windows Recent folder.
            _ignored.Add(path);
            SaveLines(_ignoredPath, _ignored);

            _entries = _entries.Where(e => !string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase)).ToList();
            _refreshedUtc = DateTime.UtcNow;
            return snapshot;
        }
    }

    /// <summary>Clears all visible recent files and returns a snapshot for undo.</summary>
    public RecentHistorySnapshot ClearAll()
    {
        lock (_sync)
        {
            if (_refreshedUtc == DateTime.MinValue)
            {
                RefreshCore();
            }

            var snapshot = CaptureSnapshotLocked();

            foreach (var entry in _entries)
            {
                _ignored.Add(entry.Path);
            }

            SaveLines(_historyPath, []);
            SaveLines(_ignoredPath, _ignored);

            _entries = [];
            _refreshedUtc = DateTime.UtcNow;
            return snapshot;
        }
    }

    /// <summary>Restores a previously captured recent history snapshot.</summary>
    public void Restore(RecentHistorySnapshot snapshot)
    {
        lock (_sync)
        {
            SaveLines(_historyPath, snapshot.HistoryLines);
            _ignored = new HashSet<string>(snapshot.IgnoredPaths, StringComparer.OrdinalIgnoreCase);
            SaveLines(_ignoredPath, _ignored);
            _refreshedUtc = DateTime.MinValue;
            RefreshCore();
        }
    }

    private RecentHistorySnapshot CaptureSnapshotLocked() =>
        new(ReadHistoryList(), _ignored.ToList());

    private void RefreshCore()
    {
        var results = new List<RecentEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in ReadHistoryList())
        {
            if (_ignored.Contains(path) || !seen.Add(path))
            {
                continue;
            }

            if (!File.Exists(path))
            {
                continue;
            }

            var info = new FileInfo(path);
            results.Add(new RecentEntry(path, info.Name, info.DirectoryName, info.LastWriteTimeUtc));
        }

        var recentFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft",
            "Windows",
            "Recent");

        if (Directory.Exists(recentFolder))
        {
            try
            {
                foreach (var link in Directory.EnumerateFiles(recentFolder, "*.lnk"))
                {
                    if (!ShellLink.TryResolve(link, out var target, out _) || string.IsNullOrWhiteSpace(target))
                    {
                        continue;
                    }

                    if (_ignored.Contains(target) || !seen.Add(target) || !File.Exists(target))
                    {
                        continue;
                    }

                    var info = new FileInfo(target);
                    results.Add(new RecentEntry(target, info.Name, info.DirectoryName, info.LastWriteTimeUtc));
                }
            }
            catch (Exception)
            {
                // Ignore unreadable folders.
            }
        }

        _entries = results;
        _refreshedUtc = DateTime.UtcNow;
    }

    private List<string> ReadHistoryList()
    {
        var list = new List<string>();
        try
        {
            if (!File.Exists(_historyPath))
            {
                return list;
            }

            foreach (var line in File.ReadAllLines(_historyPath, Encoding.UTF8))
            {
                var value = line.Trim();
                if (value.Length > 0)
                {
                    list.Add(value);
                }
            }
        }
        catch (Exception)
        {
            // Ignore broken history files.
        }

        return list;
    }

    private static HashSet<string> LoadLinesSet(string path)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(path))
            {
                return set;
            }

            foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
            {
                var value = line.Trim();
                if (value.Length > 0)
                {
                    set.Add(value);
                }
            }
        }
        catch (Exception)
        {
            // Ignore unreadable ignore lists.
        }

        return set;
    }

    private static void SaveLines(string path, IEnumerable<string> lines)
    {
        try
        {
            File.WriteAllLines(path, lines, Encoding.UTF8);
        }
        catch (Exception)
        {
            // History persistence failures must not break the launcher.
        }
    }
}
