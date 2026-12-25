using global::Android.App;
using global::Android.Content;
using global::Android.Content.PM;
using Avalonia;
using Avalonia.Android;
using Nardy.App;

namespace Nardy.Mobile;

[Activity(Label = "Нарды", MainLauncher = true, Exported = true,
    Theme = "@style/AppTheme", WindowSoftInputMode = global::Android.Views.SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
        ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity
{
    protected override void OnPause()
    {
        Client.SetSuspended(true);
        base.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        Client.SetSuspended(false);
    }

}

[global::Android.App.Application]
public class MobileApplication : AvaloniaAndroidApplication<Client>
{
    protected MobileApplication(nint handle, global::Android.Runtime.JniHandleOwnership transfer)
        : base(handle, transfer) { }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithInterFont();
}
