using Lumio.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Lumio.Desktop.ViewModels;

public sealed record SearchResult(string Label, string Group, string Icon, Action Run, string Keywords = "", bool Blurred = false);

public sealed partial class SearchViewModel : ObservableObject
{
    private readonly MainViewModel main;
    private readonly SearchResult[] _settings;
    public GameSearch Games { get; }
    public SearchViewModel(MainViewModel main)
    {
        this.main = main;
        _settings = StaticEntries().ToArray();
        Games = main.Browse.CreateSearch();
        Games.PropertyChanged += (_, e) =>
        {
            if (GamesOnly && IsOpen && e.PropertyName == nameof(GameSearch.Cards)) ShowGames();
        };
    }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Hint), nameof(ShowEmpty))]
    private bool _gamesOnly;
    public string Hint => GamesOnly ? "Search Roblox games or enter a place ID" : "Search Lumio, settings and games";
    public bool ShowEmpty => Empty && !GamesOnly;
    [RelayCommand] private void ToggleGames() => GamesOnly = !GamesOnly;
    partial void OnGamesOnlyChanged(bool value)
    {
        if (!value) Games.Clear();
        Update();
    }

    partial void OnIsOpenChanged(bool value)
    {
        if (!value) Games.Clear();
    }

    public void OpenGames()
    {
        if (!IsOpen) Show();
        GamesOnly = true;
    }

    internal void RefreshFilter()
    {
        Games.ApplyMode();
        if (IsOpen) Update();
    }

    private void ShowGames()
    {
        var selected = Results.ElementAtOrDefault(Index)?.Keywords;
        Results = Games.Cards.Select(card => new SearchResult(card.Name, "Game", "Gamepad",
            () => card.Open.Execute(null), card.Game.PlaceId.ToString(), main.Browse.BlurSlop && card.Flagged)).ToArray();
        Index = Empty ? -1 : Math.Max(0, Array.FindIndex(Results, r => r.Keywords == selected));
    }

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowHint))]
    private string _query = "";
    public bool ShowHint => Query.Length == 0;
    [ObservableProperty] private int _index = -1;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Empty), nameof(ShowEmpty))]
    private SearchResult[] _results = [];

    public bool Empty => Results.Length == 0;
    public event Action<string>? FocusSetting;

    [RelayCommand]
    private void Show()
    {
        GamesOnly = false;
        Query = "";
        Update();
        IsOpen = true;
    }

    [RelayCommand] private void Close() => IsOpen = false;

    public void Activate(SearchResult? result = null)
    {
        result ??= Results.ElementAtOrDefault(Index);
        if (result == null) return;
        IsOpen = false;
        result.Run();
    }

    public void Move(int offset)
    {
        if (!Empty) Index = (Index + Results.Length + offset) % Results.Length;
    }

    partial void OnQueryChanged(string value) => Update();

    private void Update()
    {
        if (GamesOnly)
        {
            var previous = Games.Cards;
            if (Games.Query != Query) Games.Query = Query;
            else if (Query.Length == 0) Games.Submit();
            // Empty arrays can be shared, so switching scope may not raise a Cards notification.
            if (ReferenceEquals(previous, Games.Cards)) ShowGames();
            return;
        }
        var terms = Query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var prefix = Query.Trim();
        var preferred = new List<SearchResult>();
        var other = new List<SearchResult>();
        foreach (var entry in AllEntries())
        {
            if (!Matches(entry, terms)) continue;
            (entry.Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? preferred : other).Add(entry);
        }
        Results = [..preferred, ..other];
        Index = Empty ? -1 : 0;
    }

    private static bool Matches(SearchResult entry, string[] terms)
    {
        foreach (var term in terms)
            if (!entry.Label.Contains(term, StringComparison.OrdinalIgnoreCase)
                && !entry.Group.Contains(term, StringComparison.OrdinalIgnoreCase)
                && !entry.Keywords.Contains(term, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private IEnumerable<SearchResult> StaticEntries()
    {
        foreach (var item in main.PrimaryPages.Concat(main.AdvancedPages).Concat(main.FooterPages))
            yield return new(item.Title, "Page", item.Icon, () => item.Select.Execute(null),
                item.Page == Section.Statistics ? "playtime hours calendar daily session" : "");

        yield return new("Advanced", "Page", "Sliders", () => main.NavigateCommand.Execute(Section.Bootstrapper));
        yield return new("Profile FFlags", "Settings", "Sliders", () =>
        {
            main.NavigateCommand.Execute(Section.Profiles);
            main.ProfileFlagsOpen = true;
        });
        foreach (var spec in PlayerOptions.Globals.Concat(PlayerOptions.Flags))
        {
            var section = PlayerOptions.Globals.Contains(spec) ? Section.GlobalSettings : Section.FastFlags;
            yield return Setting(spec.Label, section) with { Keywords = $"{spec.Name} {section}" + (section == Section.FastFlags ? " FFlags" : "") };
        }
        foreach (var label in new[] { "Cursor", "Shift Lock", "Death sound", "Game font · Builder Sans Regular", "Emoji font" })
            yield return Setting(label, Section.Customize);
        foreach (var name in new[] { "Appearance", "Roblox Player", "Window title", "Dynamic title", "Cycle colour themes",
                     "Spotlight game search shortcut", "Interface font", "Motion blur", "Window backdrop", "Acrylic strength", "Theme", "Highlight colour", "Reduce motion", "Minimize on launch" })
            yield return Setting(name, Section.Settings);
        foreach (var name in new[] { "Graphics renderer", "Texture quality", "Anti-aliasing", "Use gray sky", "Hide terrain grass" })
            yield return Setting(name, Section.Graphics);

    }

    private IEnumerable<SearchResult> AllEntries()
    {
        foreach (var item in _settings) yield return item;
        foreach (var saved in main.Tools.Shortcuts)
            yield return new(saved.Name, "Shortcut", "Bolt", () => main.PlayCommand.Execute(saved.Place));
        if (main.CanLaunch)
            yield return new(main.LaunchLabel, "Action", "External", () => main.LaunchCommand.Execute(null), "player");
        yield return new("Create profile", "Action", "Plus", () =>
        {
            main.NavigateCommand.Execute(Section.Profiles);
            main.BeginCreateCommand.Execute(null);
        }, "new");
        yield return new("Refresh Player detection", "Action", "Refresh", () => main.RefreshCommand.Execute(null), "roblox status");
        if (main.Installed)
            yield return new("Check for updates", "Action", "Refresh", () => main.CheckVersionCommand.Execute(null), "roblox");
        yield return new("Refresh games", "Action", "Refresh", () => main.Browse.RefreshCommand.Execute(null), "reload discover");
        yield return new("Recently played", "Action", "History", () => main.OpenCommand.Execute(Destination.Website), "roblox continue");
        yield return new("Roblox website", "Action", "Globe", () => main.OpenCommand.Execute(Destination.Website));
        yield return new("Get Roblox", "Action", "External", () => main.OpenCommand.Execute(Destination.Download), "download install");
        yield return new("Switch theme", "Action", "Moon", () => main.ToggleThemeCommand.Execute(null), "light dark");
        yield return new("Friends on Roblox", "Action", "Friends", () => main.OpenCommand.Execute(Destination.Friends), "connections");
        yield return new("Latest Lumio release", "Action", "External", () => main.OpenCommand.Execute(Destination.Releases), "update download GitHub");
        yield return new("Server status", "Action", "Pulse", () => main.OpenCommand.Execute(Destination.Status));
        yield return new("Discover games", "Action", "Globe", () => main.OpenCommand.Execute(Destination.Charts), "roblox charts");

        foreach (var theme in main.Themes)
            yield return new(theme.Label, "Appearance", "Sun", () => theme.Choose.Execute(null), "color palette");

        foreach (var choice in main.Choices)
            yield return new(choice.Name, "Profile", "Layers", () =>
            {
                choice.Select.Execute(null);
                main.NavigateCommand.Execute(Section.Profiles);
            });
        foreach (var game in main.Browse.Catalog.Concat(main.Browse.Recent).DistinctBy(c => c.Game.PlaceId))
            if (!main.Browse.FilterSlop || !game.Flagged)
                yield return new(game.Name, "Game", "Gamepad", () => game.Open.Execute(null),
                    $"{game.Game.Name} {game.Game.Genre} {game.Game.PlaceId}", main.Browse.BlurSlop && game.Flagged);
    }

    private SearchResult Setting(string label, Section page) => new(label, "Setting", "Sliders", () =>
    {
        main.NavigateCommand.Execute(page);
        FocusSetting?.Invoke(label);
    }, page + (label == "Highlight colour" ? " color accent" : ""));
}
