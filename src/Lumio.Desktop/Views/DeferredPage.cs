using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Lumio.Desktop.Views;

internal static class DeferredPage
{
    // Keep the named page in the window, but build its controls only once the
    // visibility binding selects it. The initial page can already be selected.
    internal static void LoadOnFirstShow(this UserControl page, Action load)
    {
        page.AttachedToVisualTree += Attached;
        page.PropertyChanged += Changed;

        void Attached(object? sender, VisualTreeAttachmentEventArgs args) => TryLoad();

        void Changed(object? sender, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == Visual.IsVisibleProperty && page.IsAttachedToVisualTree()) TryLoad();
        }

        void TryLoad()
        {
            if (!page.IsVisible) return;
            page.AttachedToVisualTree -= Attached;
            page.PropertyChanged -= Changed;
            load();
        }
    }
}
