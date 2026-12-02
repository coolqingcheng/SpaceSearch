using Microsoft.Win32;
using SpaceSearch.Core.Native;

namespace SpaceSearch.Core.Apps;

/// <summary>A program that can be started by the launcher.</summary>
public sealed record AppEntry
{
    public required string Name { get; init; }

    /// <summary>Path of the executable that is started.</summary>
    public required string Target { get; init; }

    /// <summary>Path used to render the icon.</summary>
    public string? IconPath { get; init; }

    public string? Description { get; init; }

    public string? Publisher { get; init; }

    /// <summary>True when the entry came from the start menu instead of the registry.</summary>
    public bool IsShortcut { get; init; }
}

/// <summary>
/// Collects the installed applications from the registry and from the start menu.
/// The result is cached because scanning the registry is comparatively slow.
/// </summary>
public sealed class AppCatalog
{
    private readonly object _sync = new();
    private IReadOnlyList<AppEntry> _entries = [];
    private DateTime _refreshedUtc = DateTime.MinValue;

    /// <summary>How long a scan stays valid.</summary>
    public static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    /// <summary>The known applications (never null).</summary>
    public IReadOnlyList<AppEntry> Entries
    {
        get
        {
            lock (_sync)
            {
                if (_entries.Count == 0 || DateTime.UtcNow - _refreshedUtc > CacheDuration)
                {
                    RefreshCore();
                }

                return _entries;
            }
        }
    }

    /// <summary>Forces a rescan on the next access.</summary>
    public void Invalidate()
    {
        lock (_sync)
        {
            _refreshedUtc = DateTime.MinValue;
        }
    }

    /// <summary>Runs a scan in the background and returns the fresh list.</summary>
    public Task<IReadOnlyList<AppEntry>> RefreshAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            lock (_sync)
            {
                RefreshCore();
                return _entries;
            }
        }, cancellationToken);
    }

    private void RefreshCore()
    {
        var results = new List<AppEntry>();
        var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        CollectFromRegistry(results, seenTargets, seenNames);
        CollectFromStartMenu(results, seenTargets, seenNames);
        CollectFromAppsFolder(results, seenTargets, seenNames);

        _entries = results;
        _refreshedUtc = DateTime.UtcNow;
    }

    private static void CollectFromRegistry(List<AppEntry> results, HashSet<string> seenTargets, HashSet<string> seenNames)
    {
        string[] roots =
        [
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        ];

        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var root in roots)
            {
                using var key = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(root);
                if (key is null)
                {
                    continue;
                }

                foreach (var name in key.GetSubKeyNames())
                {
                    try
                    {
                        using var sub = key.OpenSubKey(name);
                        if (sub is null)
                        {
                            continue;
                        }

                        var displayName = sub.GetValue("DisplayName") as string;
                        if (string.IsNullOrWhiteSpace(displayName))
                        {
                            continue;
                        }

                        // Hide updates and system components.
                        var parent = sub.GetValue("ParentKeyName") as string;
                        if (!string.IsNullOrEmpty(parent))
                        {
                            continue;
                        }

                        var icon = sub.GetValue("DisplayIcon") as string;
                        var installLocation = sub.GetValue("InstallLocation") as string;
                        var publisher = sub.GetValue("Publisher") as string;
                        var displayVersion = sub.GetValue("DisplayVersion") as string;

                        var target = ResolveExecutable(icon, installLocation);
                        if (target is null)
                        {
                            continue;
                        }

                        if (!seenTargets.Add(target))
                        {
                            continue;
                        }

                        var cleanedName = CleanName(displayName);
                        seenNames.Add(cleanedName);

                        results.Add(new AppEntry
                        {
                            Name = cleanedName,
                            Target = target,
                            IconPath = target,
                            Description = string.IsNullOrWhiteSpace(displayVersion) ? publisher : $"{publisher} · {displayVersion}",
                            Publisher = publisher,
                        });
                    }
                    catch (Exception)
                    {
                        // A single broken entry must not break the scan.
                    }
                }
            }
        }
    }

    private static void CollectFromStartMenu(List<AppEntry> results, HashSet<string> seenTargets, HashSet<string> seenNames)
    {
        var roots = new List<string>();
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
        if (!string.IsNullOrEmpty(programData))
        {
            roots.Add(programData);
        }

        if (!string.IsNullOrEmpty(appData))
        {
            roots.Add(appData);
        }

        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    var target = ResolveShortcutTarget(file);
                    var iconPath = target ?? file;

                    if (target is not null && !seenTargets.Add(target))
                    {
                        continue;
                    }

                    var cleanedName = CleanName(name);
                    seenNames.Add(cleanedName);

                    results.Add(new AppEntry
                    {
                        Name = cleanedName,
                        Target = target ?? file,
                        IconPath = iconPath,
                        IsShortcut = true,
                    });
                }
            }
            catch (Exception)
            {
                // Access to some start menu folders may be denied.
            }
        }
    }

    private static void CollectFromAppsFolder(List<AppEntry> results, HashSet<string> seenTargets, HashSet<string> seenNames)
    {
        foreach (var item in ShellAppsFolder.Enumerate())
        {
            var cleanedName = CleanName(item.Name);
            if (string.IsNullOrWhiteSpace(cleanedName) || IsIgnoredAppName(cleanedName))
            {
                continue;
            }

            var parsingName = item.ParsingName.Trim();
            if (string.IsNullOrWhiteSpace(parsingName))
            {
                continue;
            }

            // Skip plain directories and documentation/link files exposed in AppsFolder.
            if (Directory.Exists(parsingName))
            {
                continue;
            }

            if (File.Exists(parsingName))
            {
                var ext = Path.GetExtension(parsingName);
                if (!ext.Equals(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var fileBase = Path.GetFileNameWithoutExtension(parsingName);
                if (IsUninstallerName(fileBase))
                {
                    continue;
                }

                if (!seenTargets.Add(parsingName) || !seenNames.Add(cleanedName))
                {
                    continue;
                }

                results.Add(new AppEntry
                {
                    Name = cleanedName,
                    Target = parsingName,
                    IconPath = parsingName,
                });

                continue;
            }

            // Packaged Microsoft Store / MSIX / UWP apps (AUMIDs such as "OpenAI.Codex_2p2nqsd0c76g0!App")
            // or modern desktop apps registered by AppUserModelId.
            if (parsingName.Contains('\\') && !parsingName.Contains('!'))
            {
                continue;
            }

            if (seenNames.Contains(cleanedName))
            {
                continue;
            }

            var shellTarget = ShellAppsFolder.Prefix + parsingName;
            if (!seenTargets.Add(shellTarget))
            {
                continue;
            }

            seenNames.Add(cleanedName);
            var publisher = DerivePublisherFromAumid(parsingName);
            results.Add(new AppEntry
            {
                Name = cleanedName,
                Target = shellTarget,
                IconPath = shellTarget,
                Publisher = publisher,
                Description = publisher is null ? "Windows 应用" : $"{publisher} · Windows 应用",
            });
        }
    }

    private static bool IsIgnoredAppName(string name) =>
        name.StartsWith("卸载", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase);

    private static bool IsUninstallerName(string fileBase) =>
        fileBase.Equals("unins000", StringComparison.OrdinalIgnoreCase)
        || fileBase.Equals("uninstall", StringComparison.OrdinalIgnoreCase)
        || fileBase.Equals("uninst", StringComparison.OrdinalIgnoreCase);

    internal static string? DerivePublisherFromAumid(string aumid)
    {
        var bang = aumid.IndexOf('!');
        var pkg = bang > 0 ? aumid[..bang] : aumid;
        var underscore = pkg.IndexOf('_');
        if (underscore > 0)
        {
            pkg = pkg[..underscore];
        }

        var dot = pkg.IndexOf('.');
        if (dot <= 0)
        {
            return null;
        }

        var vendor = pkg[..dot];
        if (vendor.Equals("windows", StringComparison.OrdinalIgnoreCase)
            || vendor.Equals("MicrosoftWindows", StringComparison.OrdinalIgnoreCase)
            || vendor.Equals("MicrosoftCorporationII", StringComparison.OrdinalIgnoreCase))
        {
            return "Microsoft";
        }

        if (vendor.Equals("com", StringComparison.OrdinalIgnoreCase)
            || vendor.Equals("org", StringComparison.OrdinalIgnoreCase)
            || vendor.Equals("net", StringComparison.OrdinalIgnoreCase)
            || vendor.Equals("io", StringComparison.OrdinalIgnoreCase)
            || vendor.Equals("ai", StringComparison.OrdinalIgnoreCase)
            || vendor.Equals("cc", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return vendor;
    }

    private static string? ResolveShortcutTarget(string shortcut)
    {
        try
        {
            if (!ShellLink.TryResolve(shortcut, out var target, out _))
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(target))
            {
                return null;
            }

            return File.Exists(target) ? target : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? ResolveExecutable(string? displayIcon, string? installLocation)
    {
        if (!string.IsNullOrWhiteSpace(displayIcon))
        {
            // The icon value may carry an index: "C:\app.exe,0".
            var comma = displayIcon.LastIndexOf(',');
            var path = comma > 1 ? displayIcon[..comma].Trim() : displayIcon.Trim();
            path = path.Trim('"');

            if (File.Exists(path))
            {
                return path;
            }
        }

        if (!string.IsNullOrWhiteSpace(installLocation))
        {
            try
            {
                var candidate = Directory.EnumerateFiles(installLocation, "*.exe", SearchOption.TopDirectoryOnly)
                    .FirstOrDefault(x =>
                    {
                        var name = Path.GetFileNameWithoutExtension(x);
                        return !name.Equals("unins000", StringComparison.OrdinalIgnoreCase)
                            && !name.Equals("uninstall", StringComparison.OrdinalIgnoreCase);
                    });

                if (candidate is not null)
                {
                    return candidate;
                }
            }
            catch (Exception)
            {
                // Ignore unreadable install locations.
            }
        }

        return null;
    }

    private static string CleanName(string name)
    {
        var value = name.Trim();

        foreach (var suffix in new[] { " - Shortcut", " - 快捷方式", "快捷方式", ".lnk", ".url" })
        {
            if (value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                value = value[..^suffix.Length].Trim();
            }
        }

        return value;
    }
}
