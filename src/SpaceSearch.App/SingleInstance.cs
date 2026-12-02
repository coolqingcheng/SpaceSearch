using System.IO.Pipes;
using System.Text;

namespace SpaceSearch.App;

/// <summary>
/// Makes sure that only one launcher is running and lets a second process hand its
/// command line over to the running one.
/// </summary>
internal static class SingleInstance
{
    private const string MutexName = "SpaceSearch.SingleInstance.v1";

    /// <summary>The pipe that the running instance listens on.</summary>
    public const string PipeName = "SpaceSearch.Pipe.v1";

    private static Mutex? _mutex;

    /// <summary>Tries to become the one and only running instance.</summary>
    public static bool TryAcquire()
    {
        try
        {
            // The handle lives in a static field, otherwise the garbage collector could
            // release the mutex while the launcher is still running.
            _mutex = new Mutex(true, MutexName, out var isPrimary);
            return isPrimary;
        }
        catch (Exception)
        {
            // Without a mutex a second window is opened, that is better than no launcher.
            return true;
        }
    }

    /// <summary>Sends the command line to the instance that is already running.</summary>
    public static void SignalRunningInstance(IReadOnlyList<string> arguments)
    {
        var payload = string.Join(" ", arguments.Select(argument =>
            argument.Contains(' ') ? $"\"{argument}\"" : argument));

        var bytes = Encoding.UTF8.GetBytes(payload);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                pipe.Connect(1000);

                pipe.Write(bytes, 0, bytes.Length);
                pipe.Flush();
                return;
            }
            catch (Exception)
            {
                // The other instance may still be starting up.
                Thread.Sleep(250);
            }
        }
    }
}
