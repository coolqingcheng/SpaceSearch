using Avalonia;
using Avalonia.Media;

namespace SpaceSearch.App;

/// <summary>Entry point of the launcher.</summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // The check happens before Avalonia starts. A second process must not open a
        // window of its own and must not leave a console behind.
        if (!SingleInstance.TryAcquire())
        {
            SingleInstance.SignalRunningInstance(args);
            return 0;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "Segoe UI",
                FontFallbacks =
                [
                    new FontFallback { FontFamily = new FontFamily("Microsoft YaHei UI") },
                    new FontFallback { FontFamily = new FontFamily("Segoe UI Symbol") },
                ],
            })
            .LogToTrace();
}
