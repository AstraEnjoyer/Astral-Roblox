namespace Astral.Core;

public enum ModTarget { Player, Studio, Both }
public sealed record AssetPack(Guid Id, string Name, ModTarget Target = ModTarget.Player, bool Enabled = true);
public sealed record Shortcut(long Place, string Name);
public sealed record Toolkit
{
    public Dictionary<string, string> Globals { get; init; } = [];
    public AssetPack[] Packs { get; init; } = [];
    public Shortcut[] Shortcuts { get; init; } = [];
    public string Channel { get; init; } = "LIVE";
    public string StudioBuild { get; init; } = "";
    public string PlayerBuild { get; init; } = "";
    public bool ApplyProfile { get; init; } = true;
    public bool ApplyMods { get; init; } = true;
    public bool ConfirmLaunch { get; init; }
    public bool Tray { get; init; }
    public bool RotateTheme { get; init; }
    public bool PageInTitle { get; init; }
    public int Backdrop { get; init; }
    public int AcrylicStrength { get; init; } = 45;
    public int ArtworkOpacity { get; init; } = 80;
    public int MotionBlur { get; init; } = 35;
    public bool CheckUpdates { get; init; }
    public bool TrackTime { get; init; }
    public bool ShowRecent { get; init; } = true;
    public bool Personalize { get; init; } = true;
    public bool DirectPlay { get; init; }
    public Dictionary<DateOnly, long> DailySeconds { get; init; } = [];
    public long Seconds { get; init; }
    public string Font { get; init; } = "";
    public string WindowTitle { get; init; } = "Astral";
    public int Shade { get; init; } = 58;
    public bool UseWallpaper { get; init; }
    public bool Gradient { get; init; }

    public static bool Identifier(string? value) => value is { Length: > 0 and <= 80 }
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public bool Valid() => DailySeconds != null && DailySeconds.Values.All(seconds => seconds >= 0 && seconds <= Seconds)
        && Globals != null && PlayerOptions.Valid(PlayerOptions.Globals, Globals)
        && Packs is { Length: <= 100 } && Packs.All(p => p is { Name.Length: > 0 and <= 100 } && Enum.IsDefined(p.Target))
        && Packs.DistinctBy(p => p.Id).Count() == Packs.Length
        && Shortcuts != null && Shortcuts.All(s => s is { Place: > 0, Name.Length: > 0 and <= 120 })
        && Identifier(Channel) && (StudioBuild == "" || Identifier(StudioBuild)) && (PlayerBuild == "" || Identifier(PlayerBuild))
        && Font is { Length: <= 150 } && Font.IndexOfAny([':', '/', '\\', '#']) < 0
        && WindowTitle is { Length: > 0 and <= 32 } && !WindowTitle.Any(char.IsControl)
        && ArtworkOpacity is >= 0 and <= 100 && MotionBlur is >= 0 and <= 100
        && AcrylicStrength is >= 0 and <= 100 && Shade is >= 40 and <= 90 && Seconds >= 0 && Backdrop is >= 0 and <= 3;
}
