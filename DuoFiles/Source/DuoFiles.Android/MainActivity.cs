using global::Android.App;
using global::Android.Content;
using global::Android.Content.PM;
using Avalonia;
using Avalonia.Android;
using DuoFiles.App;

namespace DuoFiles.Mobile;

[Activity(Label = "DuoFiles", MainLauncher = true, Exported = true,
    Theme = "@style/AppTheme", WindowSoftInputMode = global::Android.Views.SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
        ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
    {
        Client.SharedStorage = OpenShared;
        base.OnCreate(savedInstanceState);
    }

    private string? OpenShared()
    {
        if (global::Android.OS.Environment.IsExternalStorageManager)
            return global::Android.OS.Environment.ExternalStorageDirectory?.AbsolutePath;
        try
        {
            StartActivity(new Intent(global::Android.Provider.Settings.ActionManageAppAllFilesAccessPermission,
                global::Android.Net.Uri.Parse("package:" + PackageName)));
        }
        catch (ActivityNotFoundException)
        {
            StartActivity(new Intent(global::Android.Provider.Settings.ActionManageAllFilesAccessPermission));
        }
        return null;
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
