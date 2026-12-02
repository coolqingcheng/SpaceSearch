using System.Diagnostics;
using Microsoft.Win32;

namespace SpaceSearch.Core.Everything;

/// <summary>Locates and silently launches a locally installed Everything instance.</summary>
public static class EverythingLauncher
{
    /// <summary>Returns the path to <c>Everything.exe</c> if installed, otherwise <c>null</c>.</summary>
    public static string? FindExecutable()
    {
        var candidates = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Everything", "Everything.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Everything", "Everything.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Everything 1.5a", "Everything64.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Everything 1.5a", "Everything.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Everything", "Everything.exe"),
        };

        foreach (var path in candidates)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                return path;
            }
        }

        // Check Windows App Paths and Uninstall registry entries as fallback.
        var regPath = FindInRegistry();
        return regPath is not null && File.Exists(regPath) ? regPath : null;
    }

    /// <summary>Starts Everything silently in the background (<c>-startup</c>).</summary>
    public static bool TryStart(out string? exePath)
    {
        exePath = FindExecutable();
        if (exePath is null)
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exePath, "-startup")
            {
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string? FindInRegistry()
    {
        string[] appPathKeys =
        [
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Everything.exe",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Everything",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Everything",
        ];

        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var subKeyPath in appPathKeys)
            {
                try
                {
                    using var key = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(subKeyPath);
                    if (key is null)
                    {
                        continue;
                    }

                    var direct = key.GetValue(null) as string;
                    if (!string.IsNullOrWhiteSpace(direct) && File.Exists(direct.Trim('"')))
                    {
                        return direct.Trim('"');
                    }

                    var installLoc = key.GetValue("InstallLocation") as string;
                    if (!string.IsNullOrWhiteSpace(installLoc))
                    {
                        var exe = Path.Combine(installLoc.Trim('"'), "Everything.exe");
                        if (File.Exists(exe))
                        {
                            return exe;
                        }
                    }

                    var displayIcon = key.GetValue("DisplayIcon") as string;
                    if (!string.IsNullOrWhiteSpace(displayIcon))
                    {
                        var comma = displayIcon.LastIndexOf(',');
                        var cleaned = (comma > 1 ? displayIcon[..comma] : displayIcon).Trim().Trim('"');
                        if (cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(cleaned))
                        {
                            return cleaned;
                        }
                    }
                }
                catch (Exception)
                {
                    // Ignore unreadable registry entries.
                }
            }
        }

        return null;
    }
}
