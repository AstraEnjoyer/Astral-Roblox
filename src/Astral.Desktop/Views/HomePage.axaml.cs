using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Astral.Desktop.Views;

public partial class HomePage : UserControl
{
    public HomePage() => InitializeComponent();
    private void HidePicker(object? sender, RoutedEventArgs e) => Picker.Flyout?.Hide();
}
