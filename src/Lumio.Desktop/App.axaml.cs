using Lumio.Core;
using Lumio.Desktop.ViewModels;
using Lumio.Desktop.Views;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Lumio.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    internal static MainViewModel CreateMainViewModel()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create);
        if (!Path.IsPathFullyQualified(local))
            local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        var directory = PreferenceStore.DataDirectory(local);
        return new MainViewModel(new PreferenceStore(directory), new Bootstrapper(new ClientSettings(directory)), Discovery.Create());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            var window = new MainWindow();
            lifetime.MainWindow = window;
            _ = InstanceActivation.ListenAsync(
                () => Avalonia.Threading.Dispatcher.UIThread.Post(window.ShowWindow), window.Lifetime);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
