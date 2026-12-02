using System.Diagnostics;
using SpaceSearch.Core.Native;

namespace SpaceSearch.Core.Search;

/// <summary>Starts files, folders and programs.</summary>
public static class Launcher
{
    /// <summary>Opens the given path with the default handler.</summary>
    public static bool Open(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            if (path.StartsWith(ShellAppsFolder.Prefix, StringComparison.OrdinalIgnoreCase))
            {
                var aumid = path[ShellAppsFolder.Prefix.Length..];
                if (ShellAppsFolder.TryActivateApp(aumid))
                {
                    return true;
                }

                Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true });
                return true;
            }

            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Opens the explorer and selects the given file.</summary>
    public static bool ShowInExplorer(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
