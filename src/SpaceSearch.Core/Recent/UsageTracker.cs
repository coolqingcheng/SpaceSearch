using System.Text;

namespace SpaceSearch.Core.Recent;

/// <summary>
/// Counts how often a program or file was started, so that the launcher can
/// suggest the most used entries.
/// </summary>
public sealed class UsageTracker
{
    private readonly string _path;
    private readonly object _sync = new();
    private Dictionary<string, int> _counts = new(StringComparer.OrdinalIgnoreCase);

    public UsageTracker()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceSearch");

        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "usage.txt");
        Load();
    }

    /// <summary>How often the given path was started.</summary>
    public int CountOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return 0;
        }

        lock (_sync)
        {
            return _counts.TryGetValue(path, out var count) ? count : 0;
        }
    }

    /// <summary>Increments the counter of the given path.</summary>
    public void Increment(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        lock (_sync)
        {
            _counts[path] = CountOf(path) + 1;
        }

        Save();
    }

    /// <summary>Removes a single path from usage history and returns its previous count.</summary>
    public int Remove(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return 0;
        }

        int previous;
        lock (_sync)
        {
            if (!_counts.Remove(path, out previous))
            {
                return 0;
            }
        }

        Save();
        return previous;
    }

    /// <summary>Sets a specific usage count for a path (used to undo a single removal).</summary>
    public void SetCount(string? path, int count)
    {
        if (string.IsNullOrWhiteSpace(path) || count <= 0)
        {
            return;
        }

        lock (_sync)
        {
            _counts[path] = count;
        }

        Save();
    }

    /// <summary>Clears all usage history and returns a snapshot that can be restored.</summary>
    public Dictionary<string, int> ClearAll()
    {
        Dictionary<string, int> snapshot;
        lock (_sync)
        {
            snapshot = new Dictionary<string, int>(_counts, StringComparer.OrdinalIgnoreCase);
            _counts.Clear();
        }

        Save();
        return snapshot;
    }

    /// <summary>Restores a previously cleared usage snapshot.</summary>
    public void Restore(IReadOnlyDictionary<string, int> snapshot)
    {
        lock (_sync)
        {
            _counts = new Dictionary<string, int>(snapshot, StringComparer.OrdinalIgnoreCase);
        }

        Save();
    }

    /// <summary>The most used paths.</summary>
    public IReadOnlyList<(string Path, int Count)> Top(int count)
    {
        lock (_sync)
        {
            return _counts
                .Where(pair => pair.Value > 0)
                .OrderByDescending(pair => pair.Value)
                .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Take(count)
                .Select(pair => (pair.Key, pair.Value))
                .ToList();
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(_path, Encoding.UTF8))
            {
                var parts = line.Split('\t');
                if (parts.Length == 2 && int.TryParse(parts[1], out var count))
                {
                    counts[parts[0]] = count;
                }
            }

            lock (_sync)
            {
                _counts = counts;
            }
        }
        catch (Exception)
        {
            // A broken usage file must not break the launcher.
        }
    }

    private void Save()
    {
        try
        {
            lock (_sync)
            {
                var builder = new StringBuilder();
                foreach (var pair in _counts)
                {
                    builder.Append(pair.Key).Append('\t').Append(pair.Value).Append('\n');
                }

                File.WriteAllText(_path, builder.ToString(), Encoding.UTF8);
            }
        }
        catch (Exception)
        {
            // The usage statistics are optional.
        }
    }
}
