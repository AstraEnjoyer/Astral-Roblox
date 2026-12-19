using System.Collections.ObjectModel;
using System.Text.Json;
using Astral.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

public sealed record ServerRow(Server Server, IRelayCommand Join)
{
    public string[] Tokens { get; } = PortraitKeys(Server).Distinct().Take(Math.Clamp(Server.Playing, 0, 5)).ToArray();
    private static IEnumerable<string> PortraitKeys(Server server)
    {
        var tokens = (server.PlayerTokens ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).ToArray();
        if (tokens.Length > 0) return tokens;
        return (server.Players ?? []).OfType<PublicPlayer>().Select(p => p.UserId > 0 ? p.UserId : p.Id)
            .Where(id => id > 0).Select(id => $"user:{id}");
    }
    public bool Available => Server.Playing < Server.MaxPlayers;
    public string Action => Available ? "Join" : "Full";
    public string Population => $"{Server.Playing} / {Server.MaxPlayers} players";
    public string Performance => (Server.Ping > 0 ? $"{Server.Ping} ms" : "Ping unavailable")
        + (Server.Fps > 0 ? $"  ·  {Server.Fps:0} FPS" : "");
    public bool HasPortraits => Tokens.Length > 0;
    public string Remaining => Server.Playing > Tokens.Length ? $"+{Server.Playing - Tokens.Length}" : "";
    public string Spots => (Server.MaxPlayers - Server.Playing) switch
    {
        <= 0 => "Server full",
        1 => "1 spot open",
        var n => $"{n} spots open"
    };
}

public sealed partial class ServerBrowserModel : ObservableObject, IDisposable
{
    private readonly IDiscovery? _service;
    private readonly long _place;
    private readonly Func<long, Guid?, Task> _join;
    private readonly HashSet<string> _used = [];
    private CancellationTokenSource? _request;
    private string? _cursor;
    private bool _disposed;
    public ObservableCollection<ServerRow> Rows { get; } = [];
    public ObservableCollection<ServerRow> Visible { get; } = [];
    public string[] Orders { get; } = ["Best ping", "Most players", "Least players"];
    [ObservableProperty] private int _order;
    [ObservableProperty] private bool _excludeFull = true;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _expanded;
    [ObservableProperty] private int _columns = 2;
    public bool More => _cursor != null && Expanded && !Busy;
    public string ToggleLabel => Expanded ? "Show less" : "Show All";

    public ServerBrowserModel(IDiscovery? service, long place, Func<long, Guid?, Task> join)
    {
        _service = service;
        _place = place;
        _join = join;
        Rows.CollectionChanged += (_, _) => { if (!Busy) Sync(); };
    }

    private void Sync()
    {
        int count = Expanded ? Rows.Count : Math.Min(Columns * 2, Rows.Count);
        for (int i = 0; i < count; i++)
        {
            if (i < Visible.Count && Visible[i] == Rows[i]) continue;
            Visible.Insert(i, Rows[i]);
        }
        while (Visible.Count > count) Visible.RemoveAt(Visible.Count - 1);
    }

    partial void OnColumnsChanged(int value) => Sync();
    partial void OnOrderChanged(int value) { if (value >= 0) _ = LoadAsync(); }
    partial void OnExcludeFullChanged(bool value) => _ = LoadAsync();
    partial void OnExpandedChanged(bool value)
    {
        OnPropertyChanged(nameof(ToggleLabel));
        Sync();
    }

    [RelayCommand] private Task Refresh() => LoadAsync();
    [RelayCommand] private Task Toggle()
    {
        Expanded = !Expanded;
        return Expanded ? LoadAsync() : Task.CompletedTask;
    }

    public async Task LoadAsync(bool next = false)
    {
        if (_disposed || next && !More) return;
        _request?.Cancel();
        _request?.Dispose();
        _request = new();
        var token = _request.Token;
        if (!next) { _used.Clear(); _cursor = null; }
        var order = (ServerOrder)Order;
        Busy = true;
        Status = "Finding servers…";
        try
        {
            if (_service == null) throw new HttpRequestException();
            var page = await _service.ServersAsync(_place, _cursor, token, order, ExcludeFull, Expanded ? 50 : 10);
            if (token.IsCancellationRequested) return;
            if (!next) Rows.Clear();
            int before = Rows.Count;
            var seen = Rows.Select(row => row.Server.Id).ToHashSet();
            foreach (var server in page.Data)
            {
                if (!seen.Add(server.Id)) continue;
                var row = new ServerRow(server, new AsyncRelayCommand(() => _join(_place, server.Id)));
                var i = Rows.Count;
                while (i > 0 && OnlineTools.SortKey(Rows[i - 1].Server, order) > OnlineTools.SortKey(server, order)) i--;
                Rows.Insert(i, row);
            }
            _cursor = !string.IsNullOrWhiteSpace(page.NextPageCursor) && _used.Add(page.NextPageCursor)
                ? page.NextPageCursor : null;
            Status = Rows.Count == 0 ? "No matching public servers." : "";
            if (next && Rows.Count == before) _cursor = null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or OperationCanceledException or InvalidDataException)
        {
            if (!token.IsCancellationRequested)
            {
                _cursor = null;
                if (!next) Rows.Clear();
                Status = "Servers unavailable. Try refreshing.";
            }
        }
        finally
        {
            if (!token.IsCancellationRequested) { Busy = false; Sync(); }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _request?.Cancel();
        _request?.Dispose();
    }
}
