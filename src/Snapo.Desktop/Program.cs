using Avalonia;

namespace Snapo.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Snapo.App.UpdateService.Platform = new WindowsUpdatePlatform();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<Snapo.App.App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
