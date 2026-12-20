using System.Net;
using Astral.Core;
using Astral.Desktop.ViewModels;

namespace Astral.Tests;

public sealed class DiscoveryTests : Fixture
{
    [Fact]
    public void AppearanceSurvivesRestartAndOldPreferencesStillLoad()
    {
        File.WriteAllText(Path.Combine(Root, "preferences.json"), """{"Theme":"Dark"}""");
        var model = new MainViewModel(Store, PlayerService);
        Assert.Equal(Highlight.Blue, model.Highlight);
        Assert.Equal(ColourScheme.Classic, model.CurrentTheme.Name);
        var changes = 0;
        model.ThemeChanged += () => changes++;
        model.Colours.Single(c => c.Value == Highlight.Teal).Choose!.Execute(null);
        model.Artwork = true;
        Assert.Equal(2, changes);
        var next = new MainViewModel(Store, PlayerService);
        Assert.True(next.Artwork);
        Assert.Equal(Highlight.Teal, next.Highlight);
        Assert.Equal((int)Appearance.Dark, next.ThemeIndex);
    }

    [Fact]
    public async Task MonitorTracksInstallationRunningExitAndUninstall()
    {
        PlayerService.SupportsPlayer = true;
        var model = new MainViewModel(Store, PlayerService);
        Assert.False(model.Installed);
        PlayerService.Installation = new Player("version-one");
        await model.PollAsync(true, default);
        Assert.True(model.Installed);
        PlayerService.Running = true;
        PlayerService.Recents = [Game.Catalog[0].PlaceId, 42];
        await model.PollAsync(false, default);
        Assert.True(model.Running);
        Assert.False(model.CanLaunch);
        Assert.Equal("Blox Fruits", model.Browse.Recent[0].Name);
        Assert.Equal("Place 42", model.Browse.Recent[1].Name);
        PlayerService.Running = false;
        await model.PollAsync(false, default);
        Assert.True(model.CanLaunch);
        PlayerService.Installation = null;
        await model.PollAsync(false, default);
        Assert.False(model.Installed);
    }

    [Fact]
    public void HistoryUsesLatestLocalPlayerJoinsOnly()
    {
        File.WriteAllText(Path.Combine(Root, "Studio.log"), "Joining game 'abc' place 55 at host");
        File.WriteAllText(Path.Combine(Root, "client_Player_main.log"),
            "Joining game 'abc' place 123 at address\nJoining game 'def' place 456 at address\nJoining game 'ghi' place 123 at address");
        Assert.Equal(new long[] { 123, 456 }, PlayHistory.Read(Root));
    }

    [Fact]
    public async Task DisconnectedHomeKeepsOnlyLocalSearch()
    {
        var main = new MainViewModel(Store, PlayerService, new Discovery(new HttpClient(new FakeApi(_ => throw new HttpRequestException()))));
        var browse = main.Browse;
        await browse.RefreshCommand.ExecuteAsync(null);
        Assert.True(browse.Offline);
        Assert.False(browse.Loading);
        Assert.True(browse.HasMore);
        main.Search.ShowCommand.Execute(null);
        main.Search.Query = "pizza";
        Assert.Single(main.Search.Results);
        main.Search.Activate();
        Assert.Equal(192800L, main.Experience?.Place);
        Assert.Empty(browse.Recent);
        await browse.MoreCommand.ExecuteAsync(null);
        Assert.Empty(browse.VisibleGames);
        Assert.True(browse.Offline);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EmptyOfflineFeedRecoversWithLiveResults(bool manual)
    {
        bool connected = false;
        var queries = new List<string>();
        using var client = new HttpClient(new FakeApi(request =>
        {
            if (!connected) throw new HttpRequestException();
            if (request.RequestUri!.Host == "apis.roblox.com")
            {
                queries.Add(request.RequestUri.Query);
                return """
                    {"searchResults":[{"contentGroupType":"Game","contents":[
                      {"name":"New game","rootPlaceId":123,"universeId":456},
                      {"name":"DOORS","rootPlaceId":6516141723,"universeId":2440500124}]}]}
                    """;
            }
            return """{"data":[]}""";
        }));
        using var browse = new DiscoveryViewModel(new Discovery(client), _ => { }, () => ["Horror"]);
        await browse.RefreshCommand.ExecuteAsync(null);
        Assert.True(browse.Offline);
        Assert.Empty(browse.Displayed);
        Assert.False(await browse.RefreshVisibleAsync([]));
        connected = true;
        if (manual) await browse.RefreshCommand.ExecuteAsync(null);
        else Assert.True(await browse.RefreshVisibleAsync([]));
        Assert.Contains("searchQuery=Horror", queries.First());
        Assert.False(browse.Offline);
        Assert.Equal("For you", browse.Heading);
        Assert.Equal([123L, 6516141723L], browse.Displayed.Select(c => c.Game.PlaceId).Order());
    }

    [Fact]
    public async Task PublicMetadataRequiresMatchingPlaceAndTrustedImageHost()
    {
        var service = new Discovery(new HttpClient(new FakeApi(request =>
            request.RequestUri!.Host == "games.roblox.com"
              ? """{"data":[{"id":994732206,"rootPlaceId":2753915549,"name":"Blox Fruits","playing":42},{"id":1686885941,"rootPlaceId":55,"name":"Mismatch","playing":100}]}"""
              : """{"data":[{"universeId":994732206,"thumbnails":[{"state":"Completed","imageUrl":"https://rbxcdn.com.example.com/a.png"}]}]}""")));
        var game = Assert.Single(await service.FetchAsync(Game.Catalog, default));
        Assert.Equal(42, game.Playing);
        Assert.Null(game.Thumbnail);
    }

    private sealed class FakeApi(Func<HttpRequestMessage, string> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response(request)) });
    }
}
