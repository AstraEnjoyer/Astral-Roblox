using Avalonia.Controls;

namespace Lumio.Desktop.Views;

public partial class ActivityPage : UserControl
{
    public ActivityPage() => this.LoadOnFirstShow(() => InitializeComponent());
}
