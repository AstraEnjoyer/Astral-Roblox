using System.Diagnostics;
using System.Net.Http.Json;

namespace Astral.Core;

public enum Destination { Website, Download, Status, Friends, Charts }
public record Player(string Directory)
{
    public string Version => Path.GetFileName(Directory);
    public string Executable => Path.Combine(Directory, "RobloxPlayerBeta.exe");

    public static Player? Find(string versionsDirectory)
    {
        if (!System.IO.Directory.Exists(versionsDirectory)) return null;
        return System.IO.Directory.EnumerateDirectories(versionsDirectory, "version-*")
            .Select(d => new Player(d)).Where(p => File.Exists(p.Executable))
            .OrderByDescending(p => File.GetLastWriteTimeUtc(p.Executable))
            .FirstOrDefault();
    }
}

public interface IBootstrapper
{
    bool SupportsPlayer { get; }
    Player? Detect();
    bool IsRunning();
    long[] RecentPlaces();
    void OpenGame(long placeId);
    void Open(Destination destination);
    void Launch(Player player, Graphics graphics);
    void Restore(Player player);
    Task<string> GetLatestVersionAsync();
    Task InstallAsync();
}

public sealed class Bootstrapper(ClientSettings settings) : IBootstrapper
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10) };
    public bool SupportsPlayer => OperatingSystem.IsWindows();

    public Player? Detect() => SupportsPlayer
        ? Player.Find(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Roblox", "Versions"))
        : null;

    public bool IsRunning()
    {
        if (!SupportsPlayer) return false;
        var running = Process.GetProcessesByName("RobloxPlayerBeta");
        foreach (var process in running) process.Dispose();
        return running.Length > 0;
    }

    public long[] RecentPlaces() => SupportsPlayer
        ? PlayHistory.Read(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs"))
        : [];

    public void OpenGame(long placeId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(placeId);
        Process.Start(new ProcessStartInfo($"https://www.roblox.com/games/{placeId}") { UseShellExecute = true })?.Dispose();
    }

    public void Open(Destination destination)
    {
        var url = destination switch
        {
            Destination.Download => "https://www.roblox.com/download",
            Destination.Status => "https://status.roblox.com/",
            Destination.Friends => "https://www.roblox.com/users/friends",
            Destination.Charts => "https://www.roblox.com/charts",
            _ => "https://www.roblox.com/home"
        };
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
    }

    public void Launch(Player player, Graphics graphics)
    {
        Apply(player, graphics);
        using var process = Process.Start(new ProcessStartInfo(player.Executable)
        {
            ArgumentList = { "--app" },
            WorkingDirectory = player.Directory,
            UseShellExecute = false
        }) ?? throw new InvalidOperationException("Could not start Roblox Player.");
    }

    public void Restore(Player player) => Apply(player, new Graphics());

    private void Apply(Player player, Graphics graphics)
    {
        if (!SupportsPlayer || !File.Exists(player.Executable))
            throw new InvalidOperationException("Refresh to detect Roblox Player again.");
        if (IsRunning())
            throw new InvalidOperationException("Close Roblox Player first, then try again.");
        settings.Apply(player.Directory, graphics);
    }

    public Task InstallAsync() => OperatingSystem.IsWindows()
        ? RobloxInstaller.RunAsync()
        : throw new PlatformNotSupportedException();

    public async Task<string> GetLatestVersionAsync()
    {
        var info = await Client.GetFromJsonAsync<VersionInfo>(
            "https://clientsettingscdn.roblox.com/v2/client-version/WindowsPlayer");
        return info?.ClientVersionUpload is { } version && version.StartsWith("version-", StringComparison.Ordinal)
            ? version : throw new InvalidDataException("Roblox returned an unknown version.");
    }

    private record VersionInfo(string ClientVersionUpload);
}
