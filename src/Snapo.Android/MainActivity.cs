using Android.App;
using Android.Content.PM;
using Avalonia;
using Avalonia.Android;

namespace Snapo.Android;

[Activity(
    Label = "Snapo Photo",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity<Snapo.App.App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        Snapo.App.UpdateService.Platform = new AndroidUpdatePlatform();
        return base.CustomizeAppBuilder(builder).WithInterFont();
    }
}
