using Astral.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Astral.Desktop.Views;

public partial class HomePage : UserControl
{
    public HomePage() => InitializeComponent();

    public void FocusSearch()
    {
        GameInput.Focus();
        GameInput.SelectAll();
        GameInput.BringIntoView(new Rect(0, -36, GameInput.Bounds.Width, GameInput.Bounds.Height + 72));
    }

    private void SearchKey(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel model) return;
        if (e.Key == Key.Escape) model.Browse.Search.Clear();
        else if (e.Key == Key.Enter) model.Browse.Search.Submit();
        else return;
        e.Handled = true;
    }

    private void ClearSearch(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel model) model.Browse.Search.Clear();
        GameInput.Focus();
    }

    // Avalonia runs Button.Command after Click. Closing here would detach its binding first.
    private void HidePicker(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => Picker.Flyout?.Hide());
}
