using Astral.Core;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

public sealed record HighlightChoice(Highlight Value, string Colour, string Light, string Dark)
{
    public static readonly HighlightChoice[] Palette =
    [
        new(Highlight.Violet, "#7357EA", "#6046D8", "#BCAEFF"),
        new(Highlight.Blue,   "#337BEB", "#175CC3", "#8FBDFF"),
        new(Highlight.Teal,   "#119A99", "#006C72", "#74E2DD"),
        new(Highlight.Green,  "#359A59", "#216C38", "#8EE6A7"),
        new(Highlight.Amber,  "#DC841C", "#945009", "#FFC37B"),
        new(Highlight.Rose,   "#DA4780", "#B22960", "#FF9BC1")
    ];

    public bool Selected { get; init; }
    public IRelayCommand? Choose { get; init; }
}
