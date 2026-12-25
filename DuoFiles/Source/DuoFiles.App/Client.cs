using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace DuoFiles.App;

public sealed class Client : Application
{
    public static Func<string?>? SharedStorage { get; set; }
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new Window
            {
                Title = "DuoFiles",
                Width = 1120,
                Height = 720,
                MinWidth = 350,
                MinHeight = 520,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new MainView(desktop.Args ?? [])
            };
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => new MainView([]);
        else if (ApplicationLifetime is ISingleViewApplicationLifetime phone)
            phone.MainView = new MainView([]);
        base.OnFrameworkInitializationCompleted();
    }
}
