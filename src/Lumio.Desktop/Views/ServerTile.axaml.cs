using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Lumio.Desktop.Views;

public partial class ServerTile : UserControl
{
    private bool _entered;
    public ServerTile()
    {
        InitializeComponent();
        EffectiveViewportChanged += (_, e) =>
        {
            if (!e.EffectiveViewport.Intersects(new Rect(Bounds.Size)))
            {
                if (this.FindAncestorOfType<ServerPanel>() is { Expanded: false }) _entered = false;
                return;
            }
            if (_entered) return;
            _entered = true;
            var list = this.FindAncestorOfType<ItemsControl>();
            var presenter = this.FindAncestorOfType<Avalonia.Controls.Presenters.ContentPresenter>();
            var i = presenter == null ? 0 : list?.IndexFromContainer(presenter) ?? 0;
            if (TopLevel.GetTopLevel(this) is MainWindow window)
                window.Motion.FlyIn(this, 35 * Math.Clamp(i, 0, 7));
        };
    }
}
