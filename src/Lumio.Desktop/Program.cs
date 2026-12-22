using Avalonia;

namespace Lumio.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Share the lock with older installs while moving profiles and recovery journals.
        using var mutex = new Mutex(true, "Astral.Roblox.Desktop", out var first);
        if (first) BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        else InstanceActivation.Request();
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect().WithInterFont().LogToTrace();
}
