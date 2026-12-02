using Microsoft.Win32;

namespace SpaceSearch.Core.Startup;

/// <summary>Starts SpaceSearch together with Windows.</summary>
public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SpaceSearch";

    /// <summary>
    /// The argument that is written to the run key. It tells the launcher that it was
    /// started by Windows, so it stays in the background instead of taking the focus.
    /// </summary>
    public const string BackgroundArgument = "--background";

    /// <summary>True when SpaceSearch is registered for auto start.</summary>
    public static bool IsEnabled => IsRegistered(ValueName);

    /// <summary>True when the given value of the run key exists.</summary>
    public static bool IsRegistered(string valueName)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var value = key?.GetValue(valueName) as string;
            return !string.IsNullOrWhiteSpace(value);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Adds or removes the auto start entry.</summary>
    public static bool SetEnabled(bool enabled) => SetEnabled(enabled, ValueName);

    /// <summary>Adds or removes an auto start entry.</summary>
    public static bool SetEnabled(bool enabled, string valueName)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                return false;
            }

            if (enabled)
            {
                var path = ExecutablePath();
                if (string.IsNullOrEmpty(path))
                {
                    return false;
                }

                key.SetValue(valueName, $"\"{path}\" {BackgroundArgument}", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(valueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The path that is written to the run key.</summary>
    public static string ExecutablePath()
    {
        var path = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(path))
        {
            return path;
        }

        return AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar + "SpaceSearch.exe";
    }
}