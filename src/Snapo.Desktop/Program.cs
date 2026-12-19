using Avalonia;

namespace Snapo.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<Snapo.App.App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
