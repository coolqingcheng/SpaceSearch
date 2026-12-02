using System.Globalization;
using System.Text;

namespace SpaceSearch.Core.Storage;

/// <summary>
/// Very small key/value store for the user settings.
/// A plain text file is used on purpose: it stays completely free of reflection
/// and therefore works with NativeAOT and trimming.
/// </summary>
public sealed class SettingsStore
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _path;
    private readonly object _sync = new();

    public SettingsStore(string? fileName = null)
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SpaceSearch");

        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, fileName ?? "settings.txt");
        Load();
    }

    /// <summary>Full path of the settings file.</summary>
    public string FilePath => _path;

    public string? Get(string key, string? fallback = null)
    {
        lock (_sync)
        {
            return _values.TryGetValue(key, out var value) ? value : fallback;
        }
    }

    public int GetInt(string key, int fallback)
    {
        var raw = Get(key);
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;
    }

    public bool GetBool(string key, bool fallback)
    {
        var raw = Get(key);
        if (raw is null)
        {
            return fallback;
        }

        return raw.Trim() switch
        {
            "1" or "true" or "True" or "yes" => true,
            "0" or "false" or "False" or "no" => false,
            _ => fallback,
        };
    }

    public void Set(string key, string? value)
    {
        lock (_sync)
        {
            if (value is null)
            {
                _values.Remove(key);
            }
            else
            {
                _values[key] = value;
            }
        }

        Save();
    }

    public void SetInt(string key, int value) => Set(key, value.ToString(CultureInfo.InvariantCulture));

    public void SetBool(string key, bool value) => Set(key, value ? "1" : "0");

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            foreach (var line in File.ReadAllLines(_path, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line) || line[0] == '#')
                {
                    continue;
                }

                var separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                var key = line[..separator].Trim();
                var value = line[(separator + 1)..].Trim();
                if (key.Length > 0)
                {
                    _values[key] = value;
                }
            }
        }
        catch (Exception)
        {
            // A broken settings file must not stop the application.
        }
    }

    private void Save()
    {
        try
        {
            lock (_sync)
            {
                var builder = new StringBuilder();
                foreach (var pair in _values)
                {
                    builder.Append(pair.Key).Append('=').Append(pair.Value).Append('\n');
                }

                var temporary = _path + ".tmp";
                File.WriteAllText(temporary, builder.ToString(), Encoding.UTF8);
                File.Move(temporary, _path, overwrite: true);
            }
        }
        catch (Exception)
        {
            // Ignore write errors, the settings are not critical.
        }
    }
}

