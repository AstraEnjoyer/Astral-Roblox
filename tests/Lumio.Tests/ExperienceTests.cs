using System.Net;
using Lumio.Core;
using Lumio.Desktop.ViewModels;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.Input;

namespace Lumio.Tests;

public sealed class ExperienceTests : Fixture
{
    private sealed class Responses(Func<Uri, string> reply, byte[]? image = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var uri = request.RequestUri!;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = uri.Host == "t0.rbxcdn.com" && image != null
                    ? new ByteArrayContent(image) : new StringContent(reply(uri))
            });
        }
    }

    [Fact]
    public async Task ReplayingSubplacesMovesTheUniverseAndKeepsTheLatestDestination()
    {
        using var http = new HttpClient(new Responses(uri =>
        {
            if (uri.Host == "apis.roblox.com")
            {
                long place = long.Parse(uri.Segments[^2].TrimEnd('/'));
                return $$"""{"universeId":{{(place == 101 ? 100 : place)}}}""";
            }
            if (uri.Host == "thumbnails.roblox.com") return """{"data":[]}""";
            return """{"data":[{"id":100,"rootPlaceId":100,"name":"Lobby"},{"id":200,"rootPlaceId":200,"name":"Other"},{"id":300,"rootPlaceId":300,"name":"Lobby"}]}""";
        }));
        long opened = 0;
        using var browse = new DiscoveryViewModel(new Discovery(http), place => opened = place);
        browse.SetRecent([200, 100, 100]);
        await browse.RecentLoad;
        var other = browse.Recent[0];
        browse.SetRecent([101, 200, 100]);
        await browse.RecentLoad;
        Assert.Equal([101L, 200L], browse.Recent.Select(c => c.Game.PlaceId));
        Assert.Same(other, browse.Recent[1]);
        browse.Recent[0].Open.Execute(null);
        Assert.Equal(101, opened);
        browse.SetRecent([300, 100, 101, 200]);
        await browse.RecentLoad;
        Assert.Equal([300L, 100L, 200L], browse.Recent.Select(c => c.Game.PlaceId));
        Assert.Equal(2, browse.Recent.Count(c => c.Name == "Lobby"));
    }

    [AvaloniaFact]
    public async Task DecodedCoversExpireAfterOneMinuteAndReturningResetsTheDeadline()
    {
        using var asset = AssetLoader.Open(new Uri("avares://Lumio/Assets/Lumio.png"));
        using var image = new MemoryStream();
        asset.CopyTo(image);
        int metadata = 0;
        using var http = new HttpClient(new Responses(uri =>
        {
            if (uri.Host == "apis.roblox.com") return """{"universeId":101}""";
            if (uri.Host == "thumbnails.roblox.com") return """{"data":[{"universeId":101,"thumbnails":[{"state":"Completed","imageUrl":"https://t0.rbxcdn.com/one"}]}]}""";
            metadata++;
            return """{"data":[{"id":101,"rootPlaceId":100,"name":"First"}]}""";
        }, image.ToArray()));
        using var browse = new DiscoveryViewModel(new Discovery(http), _ => { });
        browse.SetRecent([100]);
        await browse.RecentLoad;
        var recent = Assert.Single(browse.Recent);
        Assert.True(recent.HasThumbnail);
        var feed = new GameCard(Game.Catalog[0], _ => { });
        browse.VisibleGames.Add(feed);
        feed.Apply(recent.Details!);
        var original = recent.Cover;
        await browse.SetThumbnailWindow([feed], 0);
        browse.ExpireThumbnails(59_999);
        Assert.Same(original, recent.Cover);
        Assert.True(feed.HasThumbnail);
        await browse.SetThumbnailWindow([recent], 59_999);
        browse.ExpireThumbnails(60_000);
        Assert.Same(original, recent.Cover);
        await browse.SetThumbnailWindow([], 70_000);
        browse.ExpireThumbnails(119_999);
        Assert.False(feed.HasThumbnail);
        Assert.Same(original, recent.Cover);
        browse.ExpireThumbnails(130_000);
        Assert.False(recent.HasThumbnail);
        await browse.SetThumbnailWindow([recent], 130_001);
        Assert.True(recent.HasThumbnail);
        Assert.Equal(1, metadata);
    }

    [AvaloniaFact]
    public async Task OverlappingThumbnailWindowsExpireOnlyTheCoversThatStayedOffscreen()
    {
        using var browse = new DiscoveryViewModel(null, _ => { });
        var cards = Enumerable.Range(1, 8).Select(id =>
            new GameCard(new Game(id, id, $"Game {id}", "Adventure"), _ => { })).ToArray();
        foreach (var card in cards)
        {
            card.ReplaceThumbnail(new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(8, 8)));
            browse.VisibleGames.Add(card);
        }

        await browse.SetThumbnailWindow(cards[4..], 0);
        await browse.SetThumbnailWindow([cards[1], cards[5], cards[5], cards[7]], 30_000);
        browse.ExpireThumbnails(59_999);
        Assert.All(cards, card => Assert.True(card.HasThumbnail));
        browse.ExpireThumbnails(60_000);
        Assert.Equal([1, 4, 5, 6, 7], Loaded());
        browse.ExpireThumbnails(90_000);
        Assert.Equal([1, 5, 7], Loaded());

        int[] Loaded() => Enumerable.Range(0, cards.Length).Where(i => cards[i].HasThumbnail).ToArray();
    }

    [Fact]
    public async Task ResolvedRecentGenreOutweighsTitleAndDescription()
    {
        using var http = new HttpClient(new Responses(uri => uri.AbsolutePath switch
        {
            "/universes/v1/places/123/universe" => """{"universeId":901}""",
            "/v1/games" => """{"data":[{"id":901,"rootPlaceId":123,"name":"Driving Empire","description":"Survive the Piggy maze","genre":"All","genre_l1":"Horror","genre_l2":"Escape"}]}""",
            _ => """{"data":[]}"""
        }));
        using var browse = new DiscoveryViewModel(new Discovery(http), _ => { });
        foreach (var game in Game.Catalog) browse.VisibleGames.Add(new GameCard(game, _ => { }));
        browse.SetRecent([123]);
        await browse.RecentLoad;
        Assert.Equal("For you", browse.Heading);
        Assert.Equal("Piggy", browse.VisibleGames[0].Name);
        Assert.Equal("DOORS", browse.VisibleGames[1].Name);
        Assert.Equal("Driving Empire", browse.VisibleGames[2].Name);
        browse.Personalize = false;
        Assert.Equal("Discover", browse.Heading);
        Assert.Equal(Game.Catalog.Length, browse.VisibleGames.Count);
    }

    [Fact]
    public async Task BrowserOrdersFiltersAndReadsPublicPlayerFields()
    {
        var queries = new List<string>();
        using var http = new HttpClient(new Responses(uri =>
        {
            queries.Add(uri.Query);
            return """
                {"data":[
                 {"id":"692aea8a-78b6-4db6-9ca6-d401957812aa","playing":1,"maxPlayers":8,"ping":135,"players":[{"userId":123}]},
                 {"id":"692aea8a-78b6-4db6-9ca6-d401957812bb","playing":8,"maxPlayers":8,"ping":30},
                 {"id":"692aea8a-78b6-4db6-9ca6-d401957812cc","playing":4,"maxPlayers":8,"ping":58,"playerTokens":["a","a","b"]}]}
                """;
        }));
        using var browser = new ServerBrowserModel(new Discovery(http), 42, (_, _) => Task.CompletedTask);
        await browser.LoadAsync();
        Assert.Equal(2, browser.Visible.Count);
        Assert.Equal(58, browser.Visible[0].Server.Ping);
        Assert.Equal(["a", "b"], browser.Visible[0].Tokens);
        Assert.Equal("user:123", Assert.Single(browser.Visible[1].Tokens));
        browser.ExcludeFull = false;
        browser.Order = (int)ServerOrder.MostPlayers;
        await browser.LoadAsync();
        Assert.Contains("excludeFullGames=false", queries.Last());
        Assert.Contains("sortOrder=Desc", queries.Last());
        Assert.False(browser.Visible[0].Available);
        Assert.Equal([8, 4, 1], browser.Visible.Select(x => x.Server.Playing));
        browser.Order = (int)ServerOrder.LeastPlayers;
        await browser.LoadAsync();
        Assert.Contains("sortOrder=Asc", queries.Last());
        Assert.Equal([1, 4, 8], browser.Visible.Select(x => x.Server.Playing));
    }

    [Fact]
    public async Task PendingPortraitIsRetried()
    {
        int calls = 0;
        using var http = new HttpClient(new Responses(_ => ++calls == 1
            ? """{"data":[{"requestId":"0","state":"Pending"}]}"""
            : """{"data":[{"requestId":"0","state":"Completed","imageUrl":"https://tr.rbxcdn.com/headshot"}]}"""));
        var result = await new OnlineTools(http).PortraitsAsync(["opaque"], default);
        Assert.Equal("tr.rbxcdn.com", result["opaque"].Host);
        Assert.Equal(2, calls);
    }

    [AvaloniaFact]
    public async Task RecentSubplaceGetsPublicNameAndCoverAndKeepsOriginalJoinTarget()
    {
        using var asset = AssetLoader.Open(new Uri("avares://Lumio/Assets/Lumio.png"));
        using var image = new MemoryStream();
        asset.CopyTo(image);
        var instance = Guid.NewGuid();
        using var http = new HttpClient(new Responses(uri => uri.AbsolutePath switch
        {
            "/universes/v1/places/456/universe" => """{"universeId":901}""",
            "/universes/v1/places/457/universe" => throw new HttpRequestException(),
            "/v1/games" when uri.Query == "?universeIds=901" =>
                """{"data":[{"id":901,"rootPlaceId":123,"name":"Orbital","playing":42,"creator":{"name":"Test"},"description":"Explore","maxPlayers":16,"visits":100}]}""",
            "/v1/games/multiget/thumbnails" =>
                """{"data":[{"universeId":901,"thumbnails":[{"state":"Completed","imageUrl":"https://t0.rbxcdn.com/test"},{"state":"Completed","imageUrl":"https://t0.rbxcdn.com/second"},{"state":"Completed","imageUrl":"https://example.org/untrusted"}]}]}""",
            "/v1/games/456/servers/Public" => $$"""{"data":[{"id":"{{instance}}","playing":2,"maxPlayers":16,"ping":40}]}""",
            _ => throw new Xunit.Sdk.XunitException(uri.AbsoluteUri)
        }, image.ToArray()));
        PlayerService.Installation = new Player("version-test");
        PlayerService.SupportsPlayer = true;
        var model = new MainViewModel(Store, PlayerService, new Discovery(http));
        using var browse = model.Browse;
        browse.SetRecent([456, 456, 457]);
        await browse.RecentLoad;
        Assert.Equal(2, browse.Recent.Length);
        Assert.Equal("Place 457", browse.Recent[1].Name);
        var card = browse.Recent[0];
        Assert.True(card.HasThumbnail);
        var cover = card.Cover;
        browse.RefreshRecentCommand.Execute(null);
        await browse.RecentLoad;
        Assert.Same(cover, card.Cover);
        Assert.Equal("Orbital", card.Name);
        card.Open.Execute(null);
        var experience = Assert.IsType<ExperienceViewModel>(model.Experience);
        await experience.Pending;
        Assert.True(experience.HasGallery);
        Assert.Equal("1  /  2", experience.Counter);
        var first = experience.Cover;
        experience.NextImageCommand.Execute(null);
        Assert.NotSame(first, experience.Cover);
        experience.PreviousImageCommand.Execute(null);
        Assert.Same(first, experience.Cover);
        Assert.Equal("Explore", experience.Description);
        Assert.Contains("Test", experience.Byline);
        Assert.Null(PlayerService.Joined);
        await experience.PlayCommand.ExecuteAsync(null);
        Assert.Equal((456L, (Guid?)null), PlayerService.Joined);
        Assert.Same(PlayerService.Installation, PlayerService.JoinedPlayer);
        await experience.ToggleServersCommand.ExecuteAsync(null);
        var row = Assert.Single(experience.Servers);
        await Assert.IsAssignableFrom<IAsyncRelayCommand>(row.Join).ExecuteAsync(null);
        Assert.Equal((456L, (Guid?)instance), PlayerService.Joined);
        Assert.Same(PlayerService.Installation, PlayerService.JoinedPlayer);
        Assert.Null(PlayerService.OpenedPlace);
        experience.Pin.Execute(null);
        Assert.Equal(456L, Assert.Single(Store.Load().Tools.Shortcuts).Place);
        experience.Back.Execute(null);
        Assert.False(model.ViewingGame);
    }

    [Fact]
    public async Task UnavailableExperienceStillProvidesRetryAndNoBrowserFallback()
    {
        var model = new MainViewModel(Store, PlayerService);
        model.Browse.Catalog.First().Open.Execute(null);
        var experience = Assert.IsType<ExperienceViewModel>(model.Experience);
        await experience.ToggleServersCommand.ExecuteAsync(null);
        Assert.Contains("unavailable", experience.ServerStatus);
        await experience.PlayCommand.ExecuteAsync(null);
        Assert.Null(PlayerService.OpenedPlace);
        Assert.Null(PlayerService.Joined);
        Assert.NotNull(model.Notice);
        model.CloseExperience();
    }

    [Fact]
    public async Task PortraitsUseOnlyCompletedTrustedResultsAndMatchByRequestId()
    {
        using var http = new HttpClient(new Responses(uri =>
        {
            Assert.Equal("https://thumbnails.roblox.com/v1/batch", uri.AbsoluteUri);
            return """{"data":[{"requestId":"2","state":"Completed","imageUrl":"https://t3.rbxcdn.com/c"},{"requestId":"0","state":"Pending"},{"requestId":"1","state":"Completed","imageUrl":"https://evil.example.com/b"}]}""";
        }));
        var result = await new OnlineTools(http).PortraitsAsync(["one","two","three"], default);
        Assert.Equal("three", Assert.Single(result).Key);
        Assert.Equal("t3.rbxcdn.com", result["three"].Host);
        Assert.True(OnlineTools.IsModPreview(new Uri("https://cdn.froststrap.xyz/Thumbnails/Sample.jpg")));
        Assert.False(OnlineTools.IsModPreview(new Uri("https://cdn.froststrap.xyz.example.com/Thumbnails/Sample.png")));
    }
}
