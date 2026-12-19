using Avalonia.Controls;

namespace Astral.Desktop.Views;

public partial class ExperiencePage : UserControl
{
    public ExperiencePage() => InitializeComponent();

    internal void Enter()
    {
        if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not MainWindow window) return;
        window.FlyIn(Actions, 0);
        window.FlyIn(Artwork, 40);
        window.FlyIn(GameTitle, 105);
        window.FlyIn(Creator, 135);
        window.FlyIn(PlaySlot, 170);
        window.FlyIn(Stats, 185);
        window.FlyIn(ServerSlot, 210);
        window.FlyIn(AboutGame, 245);
        window.FlyIn(Dates, 285);
    }
}
