using SpaceSearch.Core.Storage;

namespace SpaceSearch.App.Services;

/// <summary>Typed access to the user settings.</summary>
public sealed class AppSettings
{
    public const string DefaultHotkey = "Alt+Space";

    private readonly SettingsStore _store = new();

    public SettingsStore Store => _store;

    /// <summary>The global shortcut, for example "Alt+Space".</summary>
    public string Hotkey
    {
        get => _store.Get("hotkey", DefaultHotkey) ?? DefaultHotkey;
        set => _store.Set("hotkey", value);
    }

    /// <summary>Start the launcher when Windows starts.</summary>
    public bool AutoStart
    {
        get => _store.GetBool("autostart", false);
        set => _store.SetBool("autostart", value);
    }

    /// <summary>Search local files through Everything.</summary>
    public bool SearchFiles
    {
        get => _store.GetBool("searchfiles", true);
        set => _store.SetBool("searchfiles", value);
    }

    /// <summary>Show the recently used documents.</summary>
    public bool ShowRecent
    {
        get => _store.GetBool("showrecent", true);
        set => _store.SetBool("showrecent", value);
    }

    /// <summary>Selected built-in theme preset id (defaults to "orange-dark").</summary>
    public string Theme
    {
        get
        {
            var stored = _store.Get("theme");
            if (!string.IsNullOrWhiteSpace(stored))
            {
                return ThemeCatalog.Resolve(stored).Id;
            }

            // Preserve legacy darktheme=false preference by mapping it to the light orange preset.
            return _store.GetBool("darktheme", true) ? ThemeCatalog.DefaultThemeId : "orange-light";
        }
        set
        {
            var preset = ThemeCatalog.Resolve(value);
            _store.Set("theme", preset.Id);
            _store.SetBool("darktheme", preset.IsDark);
        }
    }

    /// <summary>Use the dark colour scheme.</summary>
    public bool DarkTheme
    {
        get => ThemeCatalog.Resolve(Theme).IsDark;
        set => Theme = value ? ThemeCatalog.DefaultThemeId : "orange-light";
    }

    /// <summary>Automatically check GitHub Releases for new versions once per day.</summary>
    public bool AutoCheckUpdates
    {
        get => _store.GetBool("autoupdate", true);
        set => _store.SetBool("autoupdate", value);
    }

    /// <summary>ISO-8601 UTC timestamp of the last automatic update check.</summary>
    public DateTime? LastUpdateCheckUtc
    {
        get
        {
            var raw = _store.Get("lastupdatecheck");
            return DateTime.TryParse(raw, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt)
                ? dt.ToUniversalTime()
                : null;
        }
        set
        {
            _store.Set("lastupdatecheck", value?.ToUniversalTime().ToString("O") ?? string.Empty);
        }
    }

    /// <summary>Maximum number of results per section.</summary>
    public int MaxResults
    {
        get => _store.GetInt("maxresults", 20);
        set => _store.SetInt("maxresults", value);
    }
}
