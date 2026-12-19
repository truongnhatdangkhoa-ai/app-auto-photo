using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;

namespace Snapo.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new Window
            {
                Title = "Snapo Photo",
                Width = 1100,
                Height = 760,
                MinWidth = 420,
                MinHeight = 560,
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Snapo.App/Assets/logo.png"))),
                Content = new MainView(),
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            single.MainView = new MainView();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
