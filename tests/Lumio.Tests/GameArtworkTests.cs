using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Lumio.Core;
using Lumio.Desktop.ViewModels;

namespace Lumio.Tests;

public sealed class GameArtworkTests : Fixture
{
    private static Uri Url(int index) => new($"https://t0.rbxcdn.com/image-{index}");

    private sealed class Images : IDiscovery
    {
        public List<Uri> Requests { get; } = [];
        public Func<CancellationToken, Task<byte[]>> Download { get; set; } = _ => Task.FromResult(Png());

        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token)
        {
            Requests.Add(uri);
            return Download(token);
        }

        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token) =>
            Task.FromResult(games.Select(g => new GameDetails(g.PlaceId, "Valley", 1, Url(0))
            {
                Gallery = Enumerable.Range(0, 5).Select(Url).ToArray()
            }).ToArray());

        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token) =>
            throw new NotSupportedException();
    }

    private static byte[] Png()
    {
        using var asset = AssetLoader.Open(new Uri("avares://Lumio/Assets/Lumio.png"));
        using var data = new MemoryStream();
        asset.CopyTo(data);
        return data.ToArray();
    }

    [AvaloniaFact]
    public async Task GalleryReusesHomeAndReopensButManualRetryFetchesFreshImages()
    {
        var images = new Images();
        var model = new MainViewModel(Store, PlayerService, images);
        using var browse = model.Browse;
        browse.SetRecent([100]);
        await browse.RecentLoad;
        var card = Assert.Single(browse.Recent);
        Assert.Equal([Url(0)], images.Requests);
        for (int i = 0; i < 3; i++)
        {
            card.Open.Execute(null);
            var page = Assert.IsType<ExperienceViewModel>(model.Experience);
            await page.Pending;
            Assert.Equal("1  /  5", page.Counter);
            Assert.NotSame(card.Cover, page.Cover);
            Assert.Equal(Enumerable.Range(0, 5).Select(Url), images.Requests);
            if (i == 2)
            {
                page.Load();
                await page.Pending;
                Assert.Equal(Enumerable.Range(0, 5).Select(Url), images.Requests.Skip(5));
            }
            model.CloseExperience();
            Assert.True(card.HasThumbnail);
        }
    }

    [AvaloniaFact]
    public async Task InFlightCoverAndGalleryShareBytesAtIndependentResolutions()
    {
        var artwork = new GameArtwork();
        var pending = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var images = new Images { Download = token => pending.Task.WaitAsync(token) };
        var home = artwork.LoadAsync(images, Url(0), () => 384, default);
        var gallery = artwork.LoadAsync(images, Url(0), () => 768, default);
        pending.SetResult(Png());
        using var small = await home;
        using var large = await gallery;
        Assert.Single(images.Requests);
        Assert.Equal(384, small.PixelSize.Width);
        Assert.Equal(768, large.PixelSize.Width);
    }

    [AvaloniaFact]
    public async Task CancelledOwnerAndFailedDownloadDoNotBlockRetry()
    {
        var artwork = new GameArtwork();
        using var cancel = new CancellationTokenSource();
        var images = new Images { Download = async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return [];
        }};
        var home = artwork.LoadAsync(images, Url(0), () => 384, cancel.Token);
        var gallery = artwork.LoadAsync(images, Url(0), () => 768, default);
        images.Download = _ => throw new HttpRequestException();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => home);
        await Assert.ThrowsAsync<HttpRequestException>(() => gallery);
        images.Download = _ => Task.FromResult(Png());
        using var retry = await artwork.LoadAsync(images, Url(0), () => 768, default);
        Assert.Equal(3, images.Requests.Count);
    }

    [AvaloniaFact]
    public async Task OldestImagesLeaveOnByteLimitCountLimitAndExpiry()
    {
        var artwork = new GameArtwork();
        var png = Png();
        var images = new Images { Download = _ => Task.FromResult(png) };
        async Task Read(int id)
        {
            using var image = await artwork.LoadAsync(images, Url(id), () => 32, default);
        }
        for (int i = 0; i < 33; i++) await Read(i);
        await Read(32);
        Assert.Equal(33, images.Requests.Count);
        await Read(0);
        Assert.Equal(34, images.Requests.Count);
        artwork.Clear();
        images.Requests.Clear();
        images.Download = _ =>
        {
            var padded = new byte[2 * 1024 * 1024];
            png.CopyTo(padded, 0);
            return Task.FromResult(padded);
        };
        await Read(1);
        await Read(2);
        await Read(3);
        await Read(2);
        Assert.Equal(3, images.Requests.Count);
        await Read(1);
        Assert.Equal(4, images.Requests.Count);
        artwork.Expire(Environment.TickCount64 + 60_000);
        await Read(1);
        Assert.Equal(5, images.Requests.Count);
    }
}
