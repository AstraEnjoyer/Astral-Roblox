using Lumio.Core;

namespace Lumio.Tests;

public abstract class Fixture : IDisposable
{
    protected readonly string Root = Directory.CreateTempSubdirectory("LumioTests-").FullName;
    protected PreferenceStore Store => new(Root);
    protected FakeBootstrapper PlayerService { get; } = new();

    public void Dispose() => Directory.Delete(Root, true);
}

public class FakeBootstrapper : IBootstrapper
{
    public Player? Installation { get; set; }
    public bool SupportsPlayer { get; set; }
    public Player? Detect() => Installation;
    public bool Running { get; set; }
    public bool IsRunning() => Running;
    public long[] Recents { get; set; } = [];
    public long[] RecentPlaces() => Recents;
    public (long Place, Guid? Server)? Joined { get; private set; }
    public Player? JoinedPlayer { get; private set; }
    public void Join(Player player, long placeId, Guid? server)
    {
        JoinedPlayer = player;
        Joined = (placeId, server);
    }
    public long? OpenedPlace { get; private set; }
    public void OpenGame(long placeId) => OpenedPlace = placeId;
    public Graphics? Launched { get; private set; }
    public Destination? Opened { get; private set; }
    public bool Fail { get; set; }

    public Task InstallAsync()
    {
        if (Fail) throw new InvalidDataException("Untrusted installer");
        Installation = new Player("version-test");
        return Task.CompletedTask;
    }

    public void Open(Destination destination) => Opened = destination;
    public void Launch(Player player, Graphics graphics)
    {
        if (Fail) throw new IOException("Could not launch");
        Launched = graphics;
    }
    public void Restore(Player player) => Launched = null;
    public Task<string> GetLatestVersionAsync() => Task.FromResult("version-test");
}
