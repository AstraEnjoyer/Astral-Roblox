using Avalonia.Controls;

namespace Astral.Desktop.Views;

public partial class ProfilePage : UserControl
{
    public ProfilePage() => InitializeComponent();
    private void DismissFlyout(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Delete.Flyout?.Hide();
}
