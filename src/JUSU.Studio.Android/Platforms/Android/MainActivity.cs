using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace JUSU.Studio.Android;

[Activity(
    Label = "JUSU Studio",
    MainLauncher = true,
    Theme = "@style/MyTheme.NoActionBar",
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class MainActivity : AvaloniaMainActivity<App>
{
}
