using Astral.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

public sealed record PlaceRow(Shortcut Place, IRelayCommand Details, IRelayCommand Play, IRelayCommand Pin, string Label, IRelayCommand Inspect, IRelayCommand Places);
public sealed record ServerRow(Server Server, IRelayCommand Join)
{
    public string[] Tokens { get; } = (Server.PlayerTokens ?? []).Where(t => !string.IsNullOrWhiteSpace(t))
        .Distinct().Take(Math.Clamp(Server.Playing, 0, 5)).ToArray();
}

public sealed partial class MainViewModel
{
    [ObservableProperty] private string _serverId = "";
    [ObservableProperty] private string _resultHeading = "Try a game";
    [ObservableProperty] private string _gameQuery = "";
    [ObservableProperty] private PlaceRow[] _matches = [];
    [ObservableProperty] private PlaceRow[] _shortcuts = [];
    [ObservableProperty] private ServerRow[] _servers = [];
    [ObservableProperty] private string _serverTitle = "";
    [ObservableProperty] private bool _moreServers;
    private Shortcut? _place;
    private string? _serverCursor;

    private PlaceRow MakeRow(Shortcut item)
    {
        var pinned = Tools.Shortcuts.Any(s => s.Place == item.Place);
        return new(item, new RelayCommand(() => ShowExperience(Browse.Card(new(item.Place, 0, item.Name, "Roblox", -1)))), new RelayCommand(() => Play(item.Place)), new RelayCommand(() =>
        {
            var next = pinned ? Tools.Shortcuts.Where(s => s.Place != item.Place).ToArray() : [item, ..Tools.Shortcuts];
            if (SaveTools(Tools with { Shortcuts = next })) RefreshShortcuts();
        }), pinned ? "Unpin" : "Pin", new RelayCommand(() => _ = Inspect(item, null)),
            new RelayCommand(() => _ = ShowPlaces(item)));
    }

    private void RefreshShortcuts()
    {
        Shortcuts = Tools.Shortcuts.Select(MakeRow).ToArray();
        if (ResultHeading == "Try a game")
            Matches = Browse.Recent.Concat(Browse.Catalog).DistinctBy(g => g.Game.PlaceId)
                .Take(4).Select(c => MakeRow(new(c.Game.PlaceId, c.Name))).ToArray();
        Matches = Matches.Select(m => MakeRow(m.Place)).ToArray();
    }

    [RelayCommand] private Task FindGames() => ToolAction(async () =>
    {
        ResetServers();
        var query = GameQuery.Trim();
        if (query.Contains("://") && !OnlineTools.TryPlace(query, out _))
            throw new InvalidDataException("Paste a public roblox.com/games/ link or a numeric place ID.");
        ResultHeading = "Results";
        Matches = [];
        if (OnlineTools.TryPlace(query, out var id))
            Matches = [MakeRow(new(id, Browse.Catalog.FirstOrDefault(c => c.Game.PlaceId == id)?.Name ?? $"Place {id}"))];
        else
        {
            Matches = Browse.Recent.Concat(Browse.Catalog).Where(g => g.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                .DistinctBy(c => c.Game.PlaceId).Take(12).Select(c => MakeRow(new(c.Game.PlaceId, c.Name))).ToArray();
            if (_discovery != null && query.Length > 1)
            {
                var page = await _discovery.SearchAsync(query, null, CancellationToken.None);
                Matches = Matches.Concat(page.Games.Select(g => MakeRow(new(g.PlaceId, g.Name))))
                    .DistinctBy(m => m.Place.Place).Take(25).ToArray();
            }
        }
        if (Matches.Length == 0) Notice = "No matches. Try the numeric place ID from a Roblox game URL.";
    });

    private void ResetServers()
    {
        _place = null;
        ServerTitle = "";
        ServerId = "";
        MoreServers = false;
        Servers = [];
    }

    private Task ShowPlaces(Shortcut item) => ToolAction(async () =>
    {
        ResetServers();
        var results = await Online.PlacesAsync(item.Place);
        if (results.Length == 0) { Notice = "No other publicly listed places for this game."; return; }
        Matches = results.Select(MakeRow).ToArray();
        ResultHeading = item.Name + "   /   Places";
        ShowResults?.Invoke();
    });

    public event Action? ShowResults;

    [RelayCommand] private Task JoinLastServer() => ToolAction(async () =>
    {
        if (!ShowRecent || !Installed) throw new InvalidOperationException("Allow recent games and install Player first.");
        var join = await Task.Run(() => PlayHistory.LastServer(Path.Combine(Bootstrapper.Root, "logs")));
        if (join.Server == Guid.Empty) throw new InvalidDataException("No recent server ID. Try Last game.");
        JoinGame(join.Place, join.Server);
    });

    [RelayCommand] private Task JoinById() => ToolAction(() =>
    {
        if (_place == null || !Guid.TryParseExact(ServerId.Trim(), "D", out var id) || id == Guid.Empty)
            throw new InvalidDataException("Enter a valid server instance ID.");
        JoinGame(_place.Place, id);
        return Task.CompletedTask;
    });

    private Task Inspect(Shortcut item, string? cursor) => ToolAction(async () =>
    {
        if (cursor == null)
        {
            ResetServers();
            _place = item;
            ServerTitle = item.Name + "   /   Public servers";
            ShowResults?.Invoke();
        }
        var result = await Online.ServersAsync(item.Place, cursor);
        ShowResults?.Invoke();
        Servers = result.Data.Select(server => new ServerRow(server, new RelayCommand(() =>
            _ = ToolAction(() => { JoinGame(item.Place, server.Id); return Task.CompletedTask; })))).ToArray();
        MoreServers = !string.IsNullOrEmpty(_serverCursor = result.NextPageCursor);
        if (Servers.Length == 0) Notice = "No open public servers on this page.";
    });

    [RelayCommand] private Task NextServers() => _place != null && MoreServers ? Inspect(_place, _serverCursor) : Task.CompletedTask;
    [RelayCommand] private void Play(long place) => OpenGame(place);
    [RelayCommand] private void Rejoin()
    {
        if (Browse.Recent.FirstOrDefault() is { } last) OpenGame(last.Game.PlaceId);
        else Notice = "No local play history available.";
    }

    private void JoinGame(long id, Guid? server = null)
    {
        if (!Installed) throw new InvalidOperationException("Install Roblox Player to join a server.");
        _bootstrapper.Join(id, server);
    }
}
