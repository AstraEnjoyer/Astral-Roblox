using Avalonia.Controls;

namespace Lumio.Desktop.Views;

public partial class ExperiencePage : UserControl
{
    public ExperiencePage() => this.LoadOnFirstShow(() => InitializeComponent());

    internal void Enter()
    {
        if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not MainWindow window) return;
        window.Motion.FlyIn(Actions, 0);
        window.Motion.FlyIn(Artwork, 40);
        window.Motion.FlyIn(GameTitle, 105);
        window.Motion.FlyIn(Creator, 135);
        window.Motion.FlyIn(PlaySlot, 170);
        window.Motion.FlyIn(Stats, 185);
        window.Motion.FlyIn(ServerSlot, 210);
        window.Motion.FlyIn(AboutGame, 245);
        window.Motion.FlyIn(Dates, 285);
    }
}
