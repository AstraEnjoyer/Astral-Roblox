using System.Text.Json;
using Astral.Core;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ViewingGame), nameof(PageTitle), nameof(WindowTitle))]
    private ExperienceViewModel? _experience;
    public bool ViewingGame => Experience != null;

    private void ShowExperience(GameCard card)
    {
        Experience?.Dispose();
        Experience = new ExperienceViewModel(card, _discovery, StartExperience, CloseExperience,
            () => Tools.Shortcuts.Any(s => s.Place == card.Game.PlaceId),
            name => MakeRow(new Shortcut(card.Game.PlaceId, name)).Pin.Execute(null))
        {
            Website = Supported ? null : new AsyncRelayCommand(() => ToolAction(() =>
            {
                _bootstrapper.OpenGame(card.Game.PlaceId);
                return Task.CompletedTask;
            }))
        };
        RecordInterest(card.Game.PlaceId);
        Experience.Load();
    }

    public void CloseExperience()
    {
        Experience?.Dispose();
        Experience = null;
    }

    private Task StartExperience(long place, Guid? instance) => ToolAction(async () =>
    {
        Detect();
        if (!Installed || _player == null)
            throw new InvalidOperationException(Supported ? "Install Roblox Player in Settings to play." : "Direct play requires Roblox Player on Windows.");
        if (!Running && _bootstrapper is Bootstrapper client)
        {
            var player = _player;
            var snapshot = _preferences;
            await Task.Run(() => client.Configure(player, snapshot.Current.Graphics, snapshot.Tools, _store.Folder));
        }
        JoinGame(place, instance);
        if (Minimize) MinimizeRequested?.Invoke();
    });
}

public sealed partial class ExperienceViewModel : ObservableObject, IDisposable
{
    private readonly GameCard _source;
    private readonly IDiscovery? _service;
    private readonly Func<long, Guid?, Task> _join;
    private readonly CancellationTokenSource _lifetime = new();
    private string? _cursor;
    private Bitmap? _art;
    private bool _firstLoad = true;
    public long Place => _source.Game.PlaceId;
    public IImage? Cover => _art ?? _source.Cover;
    public bool MissingArt => Cover == null;
    public IRelayCommand? Website { get; init; }
    public IRelayCommand Back { get; }
    public IRelayCommand Pin { get; }
    public Task Pending { get; private set; } = Task.CompletedTask;

    [ObservableProperty] private string _pinLabel;
    [ObservableProperty] private string _name;
    [ObservableProperty] private string _byline;
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _playing = "—", _visits = "—", _favorites = "—", _capacity = "—";
    [ObservableProperty] private string _dates = "";
    [ObservableProperty] private bool _showServers;
    [ObservableProperty] private string _serverStatus = "";
    [ObservableProperty] private ServerRow[] _servers = [];
    [ObservableProperty] private bool _more;
    [ObservableProperty] private bool _loading;

    public ExperienceViewModel(GameCard source, IDiscovery? service, Func<long, Guid?, Task> join, Action back,
        Func<bool> pinned, Action<string> pin)
    {
        _source = source;
        _service = service;
        _join = join;
        _name = source.Name;
        _byline = source.Game.Genre;
        _pinLabel = pinned() ? "Unpin" : "Pin";
        Back = new RelayCommand(back);
        Pin = new RelayCommand(() => { pin(Name); PinLabel = pinned() ? "Unpin" : "Pin"; });
        if (source.Details != null) Apply(source.Details);
    }

    private void Apply(GameDetails d)
    {
        Name = d.Name;
        Byline = string.Join("   ·   ", new[] { d.Creator is { Length: > 0 } ? $"By {d.Creator}" : null,
            d.Genre ?? _source.Game.Genre }.Where(x => !string.IsNullOrWhiteSpace(x)));
        Description = d.Description?.Trim() ?? "";
        Playing = d.Playing.ToString("N0");
        Visits = d.Visits?.ToString("N0") ?? "—";
        Favorites = d.Favorites?.ToString("N0") ?? "—";
        Capacity = d.MaxPlayers?.ToString() ?? "—";
        Dates = string.Join("      ", new[] { d.Created == null ? null : $"Created  {d.Created:d}",
            d.Updated == null ? null : $"Updated  {d.Updated:d}", $"Place ID  {Place}" }.OfType<string>());
    }

    [RelayCommand] public void Load()
    {
        if (!Loading) Pending = LoadAsync(_lifetime.Token);
    }

    private async Task LoadAsync(CancellationToken token)
    {
        Loading = true;
        Status = "Loading experience…";
        try
        {
            if (_service == null) throw new HttpRequestException();
            // Newly loaded feed cards already have the complete response. A manual
            // retry always revalidates, even if the previous failure was the image.
            var details = _firstLoad ? _source.FreshDetails : null;
            _firstLoad = false;
            if (details == null)
            {
                var results = await _service.FetchAsync([_source.Game], token);
                token.ThrowIfCancellationRequested();
                details = results.FirstOrDefault(d => d.PlaceId == Place) ?? throw new InvalidDataException();
            }
            Apply(details);
            Status = "";
            if (details.Thumbnail == null) return;
            var bytes = await _service.DownloadAsync(details.Thumbnail, token);
            var image = await Task.Run(() =>
            {
                using var stream = new MemoryStream(bytes);
                return Bitmap.DecodeToWidth(stream, 768);
            }, token);
            if (token.IsCancellationRequested) { image.Dispose(); return; }
            var old = _art;
            _art = image;
            OnPropertyChanged(nameof(Cover));
            OnPropertyChanged(nameof(MissingArt));
            old?.Dispose();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or InvalidDataException
                                    or OperationCanceledException or ArgumentException or InvalidOperationException)
        {
            if (!token.IsCancellationRequested) Status = "Some details are unavailable.";
        }
        finally { if (!token.IsCancellationRequested) Loading = false; }
    }

    [RelayCommand] private Task Play() => _join(Place, null);
    [RelayCommand] private async Task ToggleServers()
    {
        ShowServers = !ShowServers;
        if (ShowServers && Servers.Length == 0) await ServerPageCommand.ExecuteAsync(false);
    }

    [RelayCommand] private async Task ServerPage(bool next)
    {
        var token = _lifetime.Token;
        ServerStatus = "Looking for open servers…";
        More = false;
        if (!next) { Servers = []; _cursor = null; }
        try
        {
            if (_service == null) throw new HttpRequestException();
            var page = await _service.ServersAsync(Place, _cursor, token);
            token.ThrowIfCancellationRequested();
            Servers = Servers.Concat(page.Data.Select(s => new ServerRow(s,
                new AsyncRelayCommand(() => _join(Place, s.Id))))).DistinctBy(r => r.Server.Id).Take(200).ToArray();
            More = Servers.Length < 200 && !string.IsNullOrEmpty(page.NextPageCursor) && _cursor != page.NextPageCursor;
            _cursor = page.NextPageCursor;
            ServerStatus = Servers.Length == 0 ? "No open public servers found." : "";
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or OperationCanceledException or InvalidDataException)
        {
            if (!token.IsCancellationRequested) ServerStatus = "Servers unavailable. Try refreshing.";
        }
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
        _art?.Dispose();
    }
}
