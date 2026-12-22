using System.Diagnostics;
using System.Net.Http.Json;

namespace Lumio.Core;

public enum Destination { Website, Download, Status, Friends, Charts, Account, Studio, Releases, Repository }
public record Player(string Directory)
{
    public string Version => Path.GetFileName(Directory);
    public string Executable => Path.Combine(Directory, "RobloxPlayerBeta.exe");

    // The URI belongs to Player's command line. Asking the shell to open it
    // depends on the user's protocol association and can launch a different build.
    public ProcessStartInfo AppStart() => StartInfo("--app");
    public ProcessStartInfo JoinStart(long placeId, Guid? server) => StartInfo(OnlineTools.Join(placeId, server));

    private ProcessStartInfo StartInfo(string argument) => new(Executable)
    {
        ArgumentList = { argument },
        WorkingDirectory = Directory,
        UseShellExecute = false
    };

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
    void Join(Player player, long placeId, Guid? server);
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

    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox");
    public string PreferredBuild { get; set; } = "";
    public static string[] Builds(bool studio)
    {
        var versions = Path.Combine(Root, "Versions");
        if (!OperatingSystem.IsWindows() || !Directory.Exists(versions)) return [];
        var executable = studio ? "RobloxStudioBeta.exe" : "RobloxPlayerBeta.exe";
        return Directory.EnumerateDirectories(versions, "version-*")
            .Where(p => Toolkit.Identifier(Path.GetFileName(p)) && File.Exists(Path.Combine(p, executable)))
            .OrderByDescending(p => File.GetLastWriteTimeUtc(Path.Combine(p, executable))).ToArray();
    }

    public Player? Detect()
    {
        var builds = Builds(false);
        var path = builds.FirstOrDefault(b => Path.GetFileName(b) == PreferredBuild) ?? builds.FirstOrDefault();
        return path == null ? null : new Player(path);
    }


    public bool IsRunning() => Running("RobloxPlayerBeta");

    public static bool Running(string name)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var running = Process.GetProcessesByName(name);
        foreach (var process in running) process.Dispose();
        return running.Length > 0;
    }

    public long[] RecentPlaces() => SupportsPlayer
        ? PlayHistory.Read(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs"))
        : [];

    public void Join(Player player, long placeId, Guid? server)
    {
        // Joining from a running client must not reapply settings or require closing it.
        EnsureAvailable(player);
        StartProcess(player.JoinStart(placeId, server));
    }

    public void OpenGame(long placeId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(placeId);
        Process.Start(new ProcessStartInfo($"https://www.roblox.com/games/{placeId}") { UseShellExecute = true })?.Dispose();
    }

    public static string DestinationUrl(Destination destination)
    {
        const string repository = "https://github.com/AstraEnjoyer/Lumio-For-Roblox";
        return destination switch
        {
            Destination.Repository => repository,
            Destination.Releases => repository + "/releases/latest",
            Destination.Account => "https://www.roblox.com/my/account",
            Destination.Studio => "https://create.roblox.com/landing",
            Destination.Download => "https://www.roblox.com/download",
            Destination.Status => "https://status.roblox.com/",
            Destination.Friends => "https://www.roblox.com/users/friends",
            Destination.Charts => "https://www.roblox.com/charts",
            _ => "https://www.roblox.com/home"
        };
    }

    public void Open(Destination destination)
    {
        Process.Start(new ProcessStartInfo(DestinationUrl(destination)) { UseShellExecute = true })?.Dispose();
    }

    public void Configure(Player player, Graphics graphics, Toolkit tools, string directory)
    {
        EnsureClosed(player);
        var profile = tools.ApplyProfile ? graphics : new Graphics();
        if (Running("RobloxStudioBeta") && (profile.MaxQuality != null || tools.Globals.Count != 0 || File.Exists(Path.Combine(directory, "overrides", "global.json"))))
            throw new InvalidOperationException("Close Studio before changing global settings.");
        var globals = new GlobalSettings(directory);
        settings.Validate(player.Directory, profile);
        globals.Validate(Root, tools.Globals, profile.MaxQuality);
        new AssetLibrary(directory).Apply(player.Directory, tools.ApplyMods ? tools.Packs : [], ModTarget.Player);
        EnsureClosed(player);
        globals.Apply(Root, tools.Globals, profile.MaxQuality);
        Apply(player, profile);
    }

    public static string? StudioPath(string preferred)
    {
        var builds = Builds(true);
        return builds.FirstOrDefault(b => Path.GetFileName(b) == preferred) ?? builds.FirstOrDefault();
    }

    public static void Studio(string directory, Toolkit tools, bool restore)
    {
        var build = StudioPath(tools.StudioBuild) ?? throw new InvalidOperationException("Install Roblox Studio first.");
        if (Running("RobloxStudioBeta")) throw new InvalidOperationException("Close Studio before applying mods.");
        new AssetLibrary(directory).Apply(build, !restore && tools.ApplyMods ? tools.Packs : [], ModTarget.Studio);
        if (restore) return;
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(build, "RobloxStudioBeta.exe"))
            { WorkingDirectory = build, UseShellExecute = false }) ?? throw new InvalidOperationException("Studio failed to start.");
    }

    public void Launch(Player player, Graphics graphics)
    {
        Apply(player, graphics);
        Start(player);
    }

    public void Start(Player player)
    {
        EnsureClosed(player);
        StartProcess(player.AppStart());
    }

    private static void StartProcess(ProcessStartInfo info)
    {
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start Roblox Player.");
    }

    public void Restore(Player player) => Apply(player, new Graphics());

    private void Apply(Player player, Graphics graphics)
    {
        EnsureClosed(player);
        settings.Apply(player.Directory, graphics);
    }

    private void EnsureAvailable(Player player)
    {
        if (!SupportsPlayer || !File.Exists(player.Executable))
            throw new InvalidOperationException("Refresh to detect Roblox Player again.");
    }

    private void EnsureClosed(Player player)
    {
        EnsureAvailable(player);
        if (IsRunning())
            throw new InvalidOperationException("Close Roblox Player first, then try again.");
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
