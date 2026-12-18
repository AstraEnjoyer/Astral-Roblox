using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Astral.Desktop.Views;

public partial class HomePage : UserControl
{
    public HomePage() => InitializeComponent();

    // Avalonia runs Button.Command after Click. Closing here would detach its binding first.
    private void HidePicker(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => Picker.Flyout?.Hide());
}
