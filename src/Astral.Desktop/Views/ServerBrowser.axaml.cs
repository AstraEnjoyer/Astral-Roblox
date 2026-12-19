using System.ComponentModel;
using Astral.Desktop.ViewModels;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Astral.Desktop.Views;

public partial class ServerBrowser : UserControl
{
    private ServerBrowserModel? _browser;
    public ServerBrowser()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as ServerBrowserModel);
        Loaded += (_, _) => Attach(DataContext as ServerBrowserModel);
        Unloaded += (_, _) => Attach(null);
        SizeChanged += (_, _) => LayoutCards();
        List.ScrollChanged += async (_, e) =>
        {
            if (_browser is { More: true } browser && e.OffsetDelta.Y > 0 &&
                List.ScrollBarMaximum.Y - List.Offset.Y < 300)
                await browser.LoadAsync(true);
        };
    }

    private void Attach(ServerBrowserModel? browser)
    {
        if (_browser == browser) return;
        if (_browser != null) _browser.PropertyChanged -= Changed;
        _browser = browser;
        if (browser == null) return;
        browser.PropertyChanged += Changed;
        List.Offset = default;
        LayoutCards();
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ServerBrowserModel.Expanded) or nameof(ServerBrowserModel.Order)
            or nameof(ServerBrowserModel.ExcludeFull))
        {
            List.Offset = default;
            LayoutCards();
        }
    }

    private void LayoutCards()
    {
        if (_browser == null) return;
        _browser.Columns = Bounds.Width >= 825 ? 3 : Bounds.Width >= 545 ? 2 : 1;
        List.MaxHeight = _browser.Expanded ? 450 : double.PositiveInfinity;
        List.VerticalScrollBarVisibility = _browser.Expanded ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }
}
