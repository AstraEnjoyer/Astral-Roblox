using Astral.Core;
using Astral.Desktop.ViewModels;
using Astral.Desktop.Views;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Astral.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    internal static MainViewModel CreateMainViewModel()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create);
        if (!Path.IsPathFullyQualified(local))
            local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        var directory = Path.Combine(local, "Astral");
        return new MainViewModel(new PreferenceStore(directory), new Bootstrapper(new ClientSettings(directory)), Discovery.Create());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            lifetime.MainWindow = new MainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
