using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace Nardy.App;

public sealed class Client : Application
{
    internal static event Action<bool>? SuspensionChanged;
    public static void SetSuspended(bool suspended) => SuspensionChanged?.Invoke(suspended);
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new Window
            {
                Title = "Нарды",
                Width = 860,
                Height = 820,
                MinWidth = 350,
                MinHeight = 520,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new MainView(desktop.Args ?? [])
            };
            desktop.MainWindow.Deactivated += (_, _) => SetSuspended(true);
            desktop.MainWindow.Activated += (_, _) => SetSuspended(false);
        }
        else if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => new MainView([]);
        else if (ApplicationLifetime is ISingleViewApplicationLifetime phone)
            phone.MainView = new MainView([]);
        base.OnFrameworkInitializationCompleted();
    }
}
