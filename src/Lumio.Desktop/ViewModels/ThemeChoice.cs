using Lumio.Core;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Lumio.Desktop.ViewModels;

// A single set of colours feeds both the window and its animated miniatures.
public sealed class ThemePalette(string surface, string sidebar, string ink, string secondary,
    string muted, string line, string hover, string ring)
{
    public IBrush Surface { get; } = Brush.Parse(surface);
    public IBrush Sidebar { get; } = Brush.Parse(sidebar);
    public IBrush Ink { get; } = Brush.Parse(ink);
    public IBrush Secondary { get; } = Brush.Parse(secondary);
    public IBrush Muted { get; } = Brush.Parse(muted);
    public IBrush Line { get; } = Brush.Parse(line);
    public IBrush Hover { get; } = Brush.Parse(hover);
    public IBrush Ring { get; } = Brush.Parse(ring);
}

public sealed record ThemeFamily(ColourScheme Name, string Swatch, ThemePalette Light, ThemePalette Dark)
{
    public static IReadOnlyList<ThemeFamily> All { get; } =
    [
        new(ColourScheme.Classic, "#989BAA",
            new("#FFFFFF", "#F7F7F9", "#191A21", "#626570", "#6C707C", "#E4E5EB", "#EDEEF2", "#CACCD5"),
            new("#1D1E23", "#16171B", "#F5F5F8", "#B5B5C1", "#A5A6B2", "#36373F", "#303137", "#555663")),
        new(ColourScheme.Ocean, "#5796CA",
            new("#F1F8FF", "#DEEDFA", "#122D46", "#405E79", "#526C85", "#C6DCED", "#CEE3F6", "#91B6D6"),
            new("#102339", "#091A2E", "#ECF7FF", "#B0CCE3", "#93B3CE", "#294763", "#203D59", "#50799B")),
        new(ColourScheme.Forest, "#51977E",
            new("#F1F9F4", "#DEEFE5", "#132E25", "#395F50", "#526F63", "#C7DFD2", "#CEE6D9", "#92BDA8"),
            new("#132A24", "#0C201A", "#EFFBF4", "#B2D5C6", "#93BBA9", "#2D4A3F", "#234335", "#517D6D")),
        new(ColourScheme.Dune, "#C58D54",
            new("#FFF8ED", "#F5E9D6", "#352719", "#695640", "#7B664F", "#E6D6BC", "#EEDCC1", "#CDB08B"),
            new("#30261E", "#231B15", "#FFF5E5", "#DEC6AB", "#C5AD91", "#524132", "#48382A", "#8B7053")),
        new(ColourScheme.Iris, "#9275D2",
            new("#F8F5FF", "#EDE7FA", "#29213E", "#584D76", "#6B6086", "#DED4F2", "#E2D9F7", "#B9A8DB"),
            new("#251F36", "#1B162B", "#F7F2FF", "#D0C4ED", "#B4A6CF", "#443959", "#3A2F50", "#706093")),
        new(ColourScheme.Bloom, "#D47898",
            new("#FFF5F8", "#F9E4EC", "#3B1E2B", "#76495C", "#865A6E", "#EFD2DF", "#F3D7E3", "#D9A6BC"),
            new("#321F2A", "#26151F", "#FFF0F6", "#E9BDCF", "#CDA2B6", "#573545", "#4C2B3C", "#925C77")),
        new(ColourScheme.Mono, "#818181",
            new("#FAFAFA", "#F0F0F0", "#101010", "#4D4D4D", "#646464", "#DEDEDE", "#E7E7E7", "#BEBEBE"),
            new("#101010", "#1B1B1B", "#FAFAFA", "#C8C8C8", "#AAAAAA", "#303030", "#282828", "#565656"))
    ];
}

public sealed partial class ThemeChoice(ThemeFamily family, Action<ColourScheme> choose) : ObservableObject
{
    public ThemeFamily Family { get; } = family;
    public string Name => Family.Name.ToString();
    public string Label => $"{Name} colour theme";
    public IRelayCommand Choose { get; } = new RelayCommand(() => choose(family.Name));
    [ObservableProperty] private bool _selected;
}
