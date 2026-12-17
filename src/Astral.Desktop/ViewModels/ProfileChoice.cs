using Astral.Core;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

public sealed class ProfileChoice(Profile profile, bool selected, Action select)
{
    public string Name => profile.Name;
    public bool Selected => selected;
    public bool Performance => profile.Preset == Preset.Performance;
    public bool Quality => profile.Preset == Preset.Quality;
    public bool Custom => profile.Preset == Preset.Custom;
    public IRelayCommand Select { get; } = new RelayCommand(select);

    public string Caption => profile.Preset switch
    {
        Preset.Custom => "Custom profile",
        _ when profile.Graphics != Profile.Create(profile.Preset).Graphics => "Customized",
        Preset.Performance => "Higher FPS",
        Preset.Quality => "Sharper visuals",
        _ => "Roblox defaults"
    };
}
