using Avalonia.Controls;
using Avalonia.Threading;

namespace Lumio.Desktop.Views;

public partial class ProfilePage : UserControl
{
    public ProfilePage() => this.LoadOnFirstShow(() => InitializeComponent());

    // Avalonia runs Button.Command after Click. Closing here would detach its binding first.
    private void DismissFlyout(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => Delete.Flyout?.Hide());
}
