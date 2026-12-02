using System.Text;

namespace SpaceSearch.App.Services;

/// <summary>
/// Writes error messages to a log file below the local application data.
/// The launcher has no console, so the log is the only way to report a problem.
/// </summary>
public static class AppLog
{
    private static readonly object Sync = new();

    /// <summary>Full path of the log file.</summary>
    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SpaceSearch",
        "error.log");

    /// <summary>Writes a message to the log, ignoring every failure.</summary>
    public static void Write(string message, Exception? exception = null)
    {
        try
        {
            lock (Sync)
            {
                var directory = Path.GetDirectoryName(FilePath)!;
                Directory.CreateDirectory(directory);

                var builder = new StringBuilder();
                builder.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("] ");
                builder.AppendLine(message);

                if (exception is not null)
                {
                    builder.AppendLine(exception.ToString());
                }

                File.AppendAllText(FilePath, builder.ToString(), Encoding.UTF8);
            }
        }
        catch (Exception)
        {
            // Logging must never throw.
        }
    }
}
