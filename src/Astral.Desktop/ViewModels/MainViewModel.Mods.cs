using Astral.Core;
using Astral.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

public sealed class PackRow(AssetPack pack, Action<AssetPack, string> change)
{
    public AssetPack Pack => pack;
    public string DraftName { get; set; } = pack.Name;
    public void Rename()
    {
        if (!string.IsNullOrWhiteSpace(DraftName) && DraftName.Trim() != Pack.Name)
            change(Pack with { Name = DraftName.Trim() }, "edit");
    }
    public string[] Targets { get; } = Enum.GetNames<ModTarget>();
    public int Target
    {
        get => (int)pack.Target;
        set { if (value >= 0 && value != Target) change(pack with { Target = (ModTarget)value }, "edit"); }
    }
    public bool Enabled
    {
        get => pack.Enabled;
        set { if (value != Enabled) change(pack with { Enabled = value }, "edit"); }
    }
    public IRelayCommand<string> Action { get; } = new RelayCommand<string>(name => change(pack, name ?? ""));
}

public sealed record PackListing(CommunityPack Pack, IAsyncRelayCommand Download);

public sealed partial class MainViewModel
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NoPacks))] private PackRow[] _packs = [];
    [ObservableProperty] private PackListing[] _community = [];
    [ObservableProperty] private string _setName = "My cursor set";
    [ObservableProperty] private string _colourA = "#FFFFFF";
    [ObservableProperty] private string _colourB = "#9577FF";
    [ObservableProperty] private int _pointer;
    [ObservableProperty] private int _shift = 3;
    public string[] Shapes { get; } = ["Arrow", "Dot", "Cross", "Ring"];
    public string[] ShiftModes { get; } = ["Roblox default", "Off", "On"];
    public int ShiftMode
    {
        get => Tools.Globals.GetValueOrDefault("ControlMode") switch { "1" => 2, "0" => 1, _ => 0 };
        set
        {
            if (value is < 0 or > 2 || value == ShiftMode) return;
            var values = new Dictionary<string, string>(Tools.Globals);
            if (value == 0) values.Remove("ControlMode");
            else values["ControlMode"] = value == 1 ? "0" : "1";
            if (SaveTools(Tools with { Globals = values })) OnPropertyChanged();
        }
    }
    public bool NoPacks => Packs.Length == 0;

    private void RefreshPacks() => Packs = Tools.Packs.Select(p => new PackRow(p, EditPack)).ToArray();

    private void EditPack(AssetPack pack, string operation)
    {
        var list = Tools.Packs.ToList();
        int index = list.FindIndex(p => p.Id == pack.Id);
        if (index < 0) return;
        if (operation == "edit") list[index] = pack;
        else
        {
            list.RemoveAt(index);
            if (operation == "up") list.Insert(Math.Max(0, index - 1), pack);
            else if (operation == "down") list.Insert(Math.Min(index + 1, list.Count), pack);
            else if (operation != "remove") return;
        }
        if (!SaveTools(Tools with { Packs = list.ToArray() })) return;
        if (operation == "remove") Notice = "Removed from the list. The ZIP is still in your packs folder.";
        RefreshPacks();
    }

    private void AddPack(AssetPack pack)
    {
        if (Tools.Packs.Length >= 100) throw new InvalidDataException("Remove a pack before adding another.");
        if (SaveTools(Tools with { Packs = [..Tools.Packs, pack] })) RefreshPacks();
    }

    [RelayCommand] private Task TintWheel() => ToolAction(async () =>
    {
        var build = _player?.Directory ?? throw new InvalidOperationException("Install Windows Player first.");
        var from = ColourA;
        var to = ColourB;
        var pack = await Task.Run(() =>
        {
            var images = AssetLibrary.WheelImages(build);
            foreach (var key in images.Keys.ToArray()) images[key] = CursorArt.Tint(images[key], from, to);
            return _library.Save("Emote wheel " + from, images);
        });
        AddPack(pack);
    }, "Emote wheel pack enabled.");

    [RelayCommand] private Task CreateSet() => ToolAction(() =>
    {
        AddPack(_library.Save(SetName.Trim(), CursorArt.Set(Pointer, Shift, ColourA, ColourB)));
        return Task.CompletedTask;
    }, "Saved and enabled. Manage this cursor set in Advanced → Mods.");

    public Task ImportAssets(IEnumerable<string> paths, string? key) => ToolAction(async () =>
    {
        foreach (var path in paths)
        {
            var pack = await Task.Run(() => key == null ? _library.Import(path) :
                _library.Save(Path.GetFileNameWithoutExtension(path), new() { [key] = AssetLibrary.ReadAsset(path) }));
            AddPack(pack);
        }
    }, "Added to active mods. Changes apply on the next Player launch through Astral.");

    public Task ExportPack(AssetPack pack, string path) => ToolAction(() => Task.Run(() =>
        File.Copy(_library.PackPath(pack.Id), path, true)), "Pack exported.");

    [RelayCommand] private Task BrowsePacks() => ToolAction(async () =>
    {
        var items = await Online.CatalogAsync();
        Community = items.Select(pack => new PackListing(pack, new AsyncRelayCommand(() => ToolAction(async () =>
            AddPack(await Task.Run(() => Online.DownloadAsync(pack, _library))),
            "Downloaded and verified. Enable the pack in your library.")))).ToArray();
        if (items.Length == 0) Notice = "No compatible listings available.";
    });
}
