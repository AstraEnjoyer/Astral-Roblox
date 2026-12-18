using Astral.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Astral.Desktop.Views;

public partial class SearchPanel : UserControl
{
    public SearchPanel() => InitializeComponent();

    private void ChangeMode(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
    {
        if (DataContext is SearchViewModel search) search.ToggleGamesCommand.Execute(null);
        Input.Focus();
        Input.CaretIndex = Input.Text?.Length ?? 0;
    }

    public void FocusInput()
    {
        Input.Focus();
        Input.SelectAll();
        if (Matches.ItemCount > 0)
        {
            Matches.SelectedIndex = 0;
            Matches.ScrollIntoView(0);
        }
    }

    public void Step(int offset)
    {
        if (DataContext is not SearchViewModel search) return;
        search.Move(offset);
        if (!search.Empty) Matches.ScrollIntoView(search.Index);
    }

    private void Dismiss(object? sender, PointerPressedEventArgs args)
    {
        if (DataContext is SearchViewModel search) search.CloseCommand.Execute(null);
    }

    private void Choose(object? sender, TappedEventArgs args)
    {
        if (DataContext is SearchViewModel search && args.Source is Visual v &&
            v.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is SearchResult result)
            search.Activate(result);
    }
}
