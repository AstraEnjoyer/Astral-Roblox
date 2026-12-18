using Astral.Core;
using Astral.Desktop.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Astral.Desktop.Views;

public partial class AvatarPage : UserControl
{
    public AvatarPage() => InitializeComponent();
    private void ZoomIn(object? sender, RoutedEventArgs e) => Stage.Zoom(.15f);
    private void ZoomOut(object? sender, RoutedEventArgs e) => Stage.Zoom(-.15f);
    private void Centre(object? sender, RoutedEventArgs e) => Stage.Zoom(0);
    private void Edit(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.DataContext is MainViewModel main) main.OpenCommand.Execute(Destination.Avatar);
    }
    private void Enter(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not AvatarViewModel model) return;
        var command = sender == User ? model.LoadCommand : model.SearchCommand;
        if (command.CanExecute(null)) command.Execute(null);
        e.Handled = true;
    }
    private void ItemClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AvatarTile tile } && DataContext is AvatarViewModel model)
            model.ViewItemCommand.Execute(tile);
    }
}
