using System.Diagnostics;
using System.Text.Json;
using Astral.Core;
using Astral.Desktop.Services;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

public sealed partial class AvatarTile(AvatarItem item) : ObservableObject
{
    public string Title => item.Name;
    public string Subtitle => item.Price is > 0 ? $"{item.Price:N0} Robux" : "View on Roblox";
    public long Id => item.Id;
    [ObservableProperty] private Bitmap? _image;
}

public sealed record Swatch(IBrush Colour, string Name, IRelayCommand Choose);

public sealed partial class AvatarViewModel : ObservableObject, IDisposable
{
    private readonly AvatarApi _api;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _itemsRequest;
    private long _user;
    private string? _cursor;
    private readonly Dictionary<int,uint> _edits = [];
    public AvatarMesh Mesh { get; private set; } = AvatarMesh.Studio();
    public IReadOnlyDictionary<int,uint> Edits => _edits;
    public event Action? Changed;
    public string[] Parts => Mesh.Parts;
    public string[] Categories { get; } = ["Currently wearing", "Hats", "Hair", "Face accessories", "Shirts", "Pants", "Back accessories"];
    private static readonly int[] Types = [0, 8, 41, 42, 11, 12, 46];
    public Swatch[] Colours { get; }
    public Swatch[] Backgrounds { get; }
    [ObservableProperty] private string _username = "";
    [ObservableProperty] private string _identity = "Studio model";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _itemStatus = "";
    [ObservableProperty] private string _keyword = "";
    [ObservableProperty] private int _part;
    [ObservableProperty] private int _category;
    [ObservableProperty] private bool _hasNext;
    [ObservableProperty] private AvatarTile[] _items = [];
    [ObservableProperty] private IBrush _background = Brush.Parse("#152947");
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Styling), nameof(Inventory), nameof(Market), nameof(Browsing))]
    private int _tab;
    public bool Styling => Tab == 0;
    public bool Inventory => Tab == 1;
    public bool Market => Tab == 2;
    public bool Browsing => !Styling;

    public AvatarViewModel(AvatarApi api)
    {
        _api = api;
        Colours = Palette(["387BFF","55D1CE","FDC256","F17494","AE93FE","F1F6FF","273147"],
            rgb => { if (Part >= 0) { _edits[Part] = rgb; Changed?.Invoke(); } });
        Backgrounds = Palette(["152947","201C3C","144345","543442","626C80","CCE4FF","ECE6DB"],
            rgb => Background = Brush.Parse($"#{rgb:X6}"));
    }

    private static Swatch[] Palette(string[] values, Action<uint> apply) => values.Select(hex =>
        new Swatch(Brush.Parse("#"+hex), "#"+hex, new RelayCommand(() => apply(Convert.ToUInt32(hex,16))))).ToArray();

    [RelayCommand] private void Style() => Tab = 0;
    [RelayCommand] private void BrowseInventory() => Tab = 1;
    [RelayCommand] private void BrowseMarket() => Tab = 2;
    [RelayCommand] private void RestorePart() { _edits.Remove(Part); Changed?.Invoke(); }
    [RelayCommand] private void Reset() { _edits.Clear(); Changed?.Invoke(); }
    [RelayCommand] private void HidePart() { if (Part >= 0) { _edits[Part] = uint.MaxValue; Changed?.Invoke(); } }
    [RelayCommand] private void Studio()
    {
        _user = 0;
        SetMesh(AvatarMesh.Studio(), "Studio model");
        if (Inventory) _ = Browse(false);
        Status = "";
    }

    private void SetMesh(AvatarMesh mesh, string title)
    {
        _edits.Clear();
        Mesh = mesh;
        OnPropertyChanged(nameof(Parts));
        Part = 0;
        Identity = title;
        Changed?.Invoke();

    }

    private static bool Expected(Exception e) => e is HttpRequestException or OperationCanceledException
        or InvalidDataException or IOException or JsonException or ArgumentException or InvalidOperationException;

    [RelayCommand] private async Task Load()
    {
        var token = _lifetime.Token;
        var text = Username.Trim();
        Status = "Loading public avatar…";
        try
        {
            _user = await _api.ResolveAsync(text, token);
            if (Inventory) _ = Browse(false);
            var files = await _api.AvatarAsync(_user, token);
            var mesh = await Task.Run(() => AvatarMesh.Parse(files), token);
            token.ThrowIfCancellationRequested();
            SetMesh(mesh, text);
            Status = "";
        }
        catch (Exception e) when (Expected(e))
        {
            if (!token.IsCancellationRequested)
                Status = e is InvalidDataException && e.Message.Length < 95 ? e.Message : "Couldn’t load the public 3D preview. Check the username or try again.";
        }
    }

    partial void OnCategoryChanged(int value) { if (Inventory && value >= 0) _ = Browse(false); }
    partial void OnTabChanged(int value) => _ = Browse(false);
    [RelayCommand] private Task Search() => Browse(false);
    [RelayCommand] private Task More() => Browse(true);
    [RelayCommand] private void ViewItem(AvatarTile tile)
    {
        try { Process.Start(new ProcessStartInfo($"https://www.roblox.com/catalog/{tile.Id}") { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        { ItemStatus = "Could not open Roblox."; }
    }

    private void ClearItems()
    {
        var old = Items;
        Items = [];
        foreach (var item in old) item.Image?.Dispose();
        HasNext = false;
    }

    private async Task Browse(bool next)
    {
        _itemsRequest?.Cancel();
        _itemsRequest?.Dispose();
        _itemsRequest = null;
        if (!next) { ClearItems(); _cursor = null; }
        if (Styling || _lifetime.IsCancellationRequested) return;
        if (Inventory && _user == 0) { ItemStatus = "Load a username or user ID to see public inventory."; return; }
        if (Inventory && (uint)Category >= Types.Length) return;
        _itemsRequest = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _itemsRequest.Token;
        HasNext = false;
        ItemStatus = "Loading items…";
        try
        {
            var page = await _api.ItemsAsync(_user, Market ? -1 : Types[Category], Keyword, _cursor, token);
            token.ThrowIfCancellationRequested();
            var cards = page.Items.Where(i => Items.All(old => old.Id != i.Id)).Select(i => new AvatarTile(i)).ToArray();
            Items = [..Items,..cards];
            HasNext = Items.Length < 80 && !string.IsNullOrEmpty(page.Next) && page.Next != _cursor;
            _cursor = page.Next;
            ItemStatus = Items.Length == 0 ? "No public items found." : "";
            if (cards.Length == 0) return;
            var urls = await _api.ThumbnailsAsync(page.Items, token);
            foreach (var group in cards.Chunk(4))
                await Task.WhenAll(group.Select(async tile =>
                {
                    if (!urls.TryGetValue(tile.Id, out var url)) return;
                    try
                    {
                        var bytes = await _api.ImageAsync(url, token);
                        token.ThrowIfCancellationRequested();
                        using var stream = new MemoryStream(bytes);
                        tile.Image = Bitmap.DecodeToWidth(stream, 144);
                    }
                    catch (Exception e) when (Expected(e)) { }
                }));
        }
        catch (Exception e) when (Expected(e))
        {
            if (!token.IsCancellationRequested)
                ItemStatus = Inventory ? "Inventory is private or unavailable." : "Marketplace unavailable. Try again.";
        }
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _itemsRequest?.Dispose();
        _lifetime.Dispose();
        ClearItems();
    }
}
