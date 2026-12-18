using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

// Adding a Section includes it in the sidebar, search and theme previews.
public enum Section { Home, Profiles, Graphics, Activity, Settings, About }

public sealed partial class NavigationItem(Section section, Action<Section> navigate) : ObservableObject
{
    private static readonly Section[] Ordered = Enum.GetValues<Section>()
        .OrderBy(IsFooter).ToArray();

    public static IReadOnlyList<Section> Pages => Ordered;
    public static int Distance(Section from, Section to) =>
        Array.IndexOf(Ordered, to) - Array.IndexOf(Ordered, from);

    public static bool IsFooter(Section page) => page is Section.Settings or Section.About;

    public Section Page { get; } = section;
    public string Title => Page == Section.About ? "About Astral" : Page.ToString();
    public string Icon => Page switch
    {
        Section.Home => "Home",
        Section.Profiles => "Layers",
        Section.Graphics => "Monitor",
        Section.Activity => "History",
        Section.Settings => "Settings",
        Section.About => "Info",
        _ => "Star"
    };
    public IRelayCommand Select { get; } = new RelayCommand(() => navigate(section));
    [ObservableProperty] private bool _selected = section == Section.Home;
}
