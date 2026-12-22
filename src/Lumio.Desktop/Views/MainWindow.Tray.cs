using Lumio.Desktop.ViewModels;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;

namespace Lumio.Desktop.Views;

public partial class MainWindow
{
    private TrayIcon? _tray;

    private void UpdateTray()
    {
        if (!OperatingSystem.IsWindows()) return;
        if (!_model.Tray)
        {
            _tray?.Dispose();
            _tray = null;
            return;
        }
        if (_tray != null) return;
        var menu = new NativeMenu();
        Add("Open Lumio", ShowWindow);
        Add("Quick Play", () => Go(Section.QuickPlay));
        Add("Profiles", () => Go(Section.Profiles));
        Add("Reopen last game", () =>
        {
            ShowWindow();
            if (!_model.AwaitingLaunch) _model.RejoinCommand.Execute(null);
        });
        Add("Advanced", () => Go(Section.Bootstrapper));
        menu.Items.Add(new NativeMenuItemSeparator());
        Add("Exit Lumio", Close);
        _tray = new TrayIcon { Icon = Icon, ToolTipText = "Lumio", Menu = menu, IsVisible = true };
        _tray.Clicked += (_, _) => ShowWindow();

        void Add(string text, Action run) => menu.Items.Add(new NativeMenuItem { Header = text, Command = new RelayCommand(run) });
        void Go(Section page)
        {
            ShowWindow();
            if (!_model.AwaitingLaunch) _model.NavigateCommand.Execute(page);
        }
    }

    internal void ShowWindow()
    {
        if (_lifetime.IsCancellationRequested) return;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }
}
