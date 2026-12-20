using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Xml;
using Astral.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    private readonly AssetLibrary _library;
    private readonly IDiscovery? _discovery;
    private static readonly OnlineTools Online = OnlineTools.Create();
    public Toolkit Tools => _preferences.Tools;
    public string Wallpaper => Path.Combine(_store.Folder, "wallpaper.png");

    private bool SaveTools(Toolkit next)
    {
        if (next == Tools) return true;
        if (!next.Valid()) { Notice = "Check the selected value and try again."; return false; }
        if (!Commit(_preferences with { Tools = next })) return false;
        OnPropertyChanged(nameof(Tools));
        OnPropertyChanged(nameof(WindowTitle));
        return true;
    }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ProfileGroups), nameof(AdvancedGroups))]
    private OptionGroup[] _groups = [];
    public OptionGroup[] ProfileGroups => Profiles ? Groups : [];
    public OptionGroup[] AdvancedGroups => Profiles ? [] : Groups;
    [ObservableProperty] private string _filter = "";
    [ObservableProperty] private bool _profileFlagsOpen;
    public bool EditingFlags => Page is Section.FastFlags or Section.Profiles;
    partial void OnProfileFlagsOpenChanged(bool value)
    {
        if (!Profiles) return;
        if (value) BuildGroups();
        else Groups = [];
    }
    public string[] QualityModes { get; } = ["Use global setting", "On", "Off"];
    public int MaxQualityMode
    {
        get => Graphics.MaxQuality switch { true => 1, false => 2, null => 0 };
        set
        {
            if (value is >= 0 and <= 2 && value != MaxQualityMode)
                ChangeGraphics(Graphics with { MaxQuality = value switch { 1 => true, 2 => false, _ => null } });
        }
    }

    [RelayCommand]
    private void ResetProfileFlags()
    {
        var defaults = Profile.Create(_preferences.Current.Preset).Graphics;
        ChangeGraphics(Graphics with { Flags = defaults.Flags, MaxQuality = defaults.MaxQuality });
        BuildGroups();
    }

    [RelayCommand] private void ToggleProfileFlags() => ProfileFlagsOpen = !ProfileFlagsOpen;
    public string[] GameShortcuts { get; } = ["Ctrl+G", "Ctrl+Shift+G", "Alt+G", "Ctrl+J"];
    public int GameShortcut
    {
        get => _preferences.GameShortcut;
        set
        {
            if (value >= 0 && value < GameShortcuts.Length && value != GameShortcut)
                Commit(_preferences with { GameShortcut = value });
        }
    }
    public string Scope => EditingFlags ? $"Profile   /   {ActiveName}" : "Across all profiles";
    public string EditorHint => EditingFlags
        ? "Only the 18 listed flags can be set. Checked values take priority over Graphics. Roblox may ignore unsupported flags."
        : "Check the values you want Astral to manage. Other settings stay with Roblox. Close Player and Studio before applying.";
    public string[] BuildChoices { get; private set; } = ["Newest installed"];
    public string[] StudioChoices { get; private set; } = ["Newest installed"];
    public string[] Channels { get; private set; } = ["LIVE", "production"];
    [ObservableProperty] private string _release = "Look up the published version for a channel.";
    [ObservableProperty] private bool _studioTarget;
    [ObservableProperty] private string _studioStatus = "Studio not detected";
    [ObservableProperty] private string _channelDraft = "LIVE";
    [ObservableProperty] private string _titleDraft = "Astral";

    private void PrepareTools(Section page)
    {
        if (page != Section.Profiles) ProfileFlagsOpen = false;
        if (page == Section.Deployment)
        {
            ChannelDraft = Tools.Channel;
            RefreshBuilds();
        }
        if (page == Section.Settings) TitleDraft = Tools.WindowTitle;
        if (page is Section.GlobalSettings or Section.FastFlags)
        {
            OnPropertyChanged(nameof(EditingFlags));
            OnPropertyChanged(nameof(Scope));
            OnPropertyChanged(nameof(EditorHint));
            if (Filter.Length == 0) BuildGroups();
            else Filter = "";
        }
        else Groups = [];
        if (page == Section.Mods) RefreshPacks();
        if (page == Section.QuickPlay) RefreshShortcuts();
    }

    partial void OnFilterChanged(string value)
    {
        if (Page is Section.GlobalSettings or Section.FastFlags) BuildGroups();
    }

    private void BuildGroups()
    {
        var flags = EditingFlags;
        var schema = flags ? PlayerOptions.Flags : PlayerOptions.Globals;
        var fallback = flags ? (Graphics with { Flags = null }).Overrides() : [];
        var values = flags ? Graphics.Flags ?? [] : Tools.Globals;
        Groups = schema.Where(s => Profiles || $"{s.Group} {s.Label} {s.Name}".Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase))
            .GroupBy(s => s.Group).Select(g => new OptionGroup(g.Key, g.Select(s =>
                new OptionRow(s, values.GetValueOrDefault(s.Name), fallback.GetValueOrDefault(s.Name),
                    value => EditOption(flags, s, value))).ToArray())).ToArray();
        OnPropertyChanged(nameof(NoMatches));
    }

    public bool NoMatches => Groups.Length == 0;

    private bool EditOption(bool flags, OptionSpec spec, string? value)
    {
        var values = new Dictionary<string, string>(flags ? Graphics.Flags ?? [] : Tools.Globals);
        try
        {
            if (value == null) values.Remove(spec.Name);
            else values[spec.Name] = spec.Normalize(value);
        }
        catch (InvalidDataException e) { Notice = e.Message; return false; }
        return ReplaceOptions(flags, values);
    }

    private bool ReplaceOptions(bool flags, Dictionary<string, string> values)
    {
        if (!flags) return SaveTools(Tools with { Globals = values });
        var next = Graphics with { Flags = values.Count > 0 ? values : null };
        ChangeGraphics(next);
        return Graphics == next;
    }

    [RelayCommand] private void ClearOptions()
    {
        if (ReplaceOptions(EditingFlags, [])) BuildGroups();
    }

    public async Task ToolAction(Func<Task> run, string? done = null)
    {
        if (Busy) return;
        Busy = true;
        Notice = null;
        try
        {
            await run();
            if (done != null && Notice == null) Notice = done;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
            or Win32Exception or InvalidOperationException or HttpRequestException or OperationCanceledException
            or FormatException or ArgumentException or JsonException or XmlException or NotSupportedException)
        {
            Notice = e switch
            {
                HttpRequestException or OperationCanceledException => "Couldn’t reach the service. Check your connection and try again.",
                JsonException or XmlException => "The settings file or response is invalid. No new settings were imported.",
                _ => e.Message
            };
        }
        finally { Busy = false; }
    }

    public Task CleanImport(string path) => ToolAction(() =>
    {
        var (data, skipped) = PlayerOptions.CleanFlags(path);
        if (ReplaceOptions(true, data))
        {
            BuildGroups();
            Notice = $"Imported {data.Count} allowed flags. Skipped {skipped} unavailable or invalid entries.";
        }
        return Task.CompletedTask;
    });

    public Task OptionsFile(string path, bool export, bool flags) => ToolAction(async () =>
    {
        if (export)
        {
            var data = flags ? Graphics.Overrides() : Tools.Globals;
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            var profile = _preferences.Active;
            var data = await Task.Run(() => !flags && path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                ? GlobalSettings.Read(path) : PlayerOptions.Import(flags ? PlayerOptions.Flags : PlayerOptions.Globals, path));
            if (flags && profile != _preferences.Active) throw new InvalidOperationException("The profile changed. Import again.");
            if (ReplaceOptions(flags, data) && Page is Section.FastFlags or Section.GlobalSettings) BuildGroups();
        }
    }, export ? "Settings exported." : "Imported. Changes apply on the next Astral launch of Player.");

    [RelayCommand] private Task ApplyNow() => ToolAction(async () =>
    {
        if (_bootstrapper is not Bootstrapper client || client.Detect() is not { } player)
            throw new InvalidOperationException("Install the Windows desktop Player first.");
        var snapshot = _preferences;
        await Task.Run(() => client.Configure(player, snapshot.Current.Graphics, snapshot.Tools, _store.Folder));
        Commit(_preferences.Log("Applied Player settings", snapshot.Current.Name));
    }, "Player settings and active mods applied.");

    public string[] Backdrops { get; } = ["Solid", "Mica", "Acrylic", "Blur"];
    public bool Acrylic => Backdrop == 2;
    public double ArtworkTransparency
    {
        get => 100 - Tools.ArtworkOpacity;
        set
        {
            if (value == ArtworkTransparency || !SaveTools(Tools with { ArtworkOpacity = 100 - (int)Math.Round(value) })) return;
            OnPropertyChanged();
            ThemeChanged?.Invoke();
        }
    }

    public double MotionBlur
    {
        get => Tools.MotionBlur;
        set
        {
            if (value != MotionBlur && SaveTools(Tools with { MotionBlur = (int)Math.Round(value) }))
                OnPropertyChanged();
        }
    }

    public double ArtworkShade
    {
        get => Tools.Shade;
        set
        {
            if (value == ArtworkShade || !SaveTools(Tools with { Shade = (int)Math.Round(value) })) return;
            OnPropertyChanged();
            ThemeChanged?.Invoke();
        }
    }
    public double AcrylicStrength
    {
        get => Tools.AcrylicStrength;
        set
        {
            if (value == AcrylicStrength || !SaveTools(Tools with { AcrylicStrength = (int)Math.Round(value) })) return;
            OnPropertyChanged();
            ThemeChanged?.Invoke();
        }
    }
    public int Backdrop
    {
        get => Tools.Backdrop;
        set
        {
            if (value == Backdrop || value < 0 || !SaveTools(Tools with { Backdrop = value })) return;
            OnPropertyChanged(nameof(Acrylic));
            OnPropertyChanged();
            ThemeChanged?.Invoke();
        }
    }

    public string WindowTitle => PageInTitle ? $"{Tools.WindowTitle} · {PageTitle}" : Tools.WindowTitle;
    public bool PageInTitle { get => Tools.PageInTitle; set { if (SaveTools(Tools with { PageInTitle = value })) OnPropertyChanged(); } }
    public bool RotateTheme { get => Tools.RotateTheme; set { if (SaveTools(Tools with { RotateTheme = value })) OnPropertyChanged(); } }
    public bool Tray { get => Tools.Tray; set { if (SaveTools(Tools with { Tray = value })) OnPropertyChanged(); } }
    public bool ConfirmLaunch { get => Tools.ConfirmLaunch; set { if (SaveTools(Tools with { ConfirmLaunch = value })) OnPropertyChanged(); } }
    public bool ApplyProfile { get => Tools.ApplyProfile; set { if (SaveTools(Tools with { ApplyProfile = value })) OnPropertyChanged(); } }
    public bool ApplyMods { get => Tools.ApplyMods; set { if (SaveTools(Tools with { ApplyMods = value })) OnPropertyChanged(); } }
    public bool CheckUpdates { get => Tools.CheckUpdates; set { if (SaveTools(Tools with { CheckUpdates = value })) OnPropertyChanged(); } }
    public bool Personalize
    {
        get => Tools.Personalize;
        set
        {
            if (!SaveTools(Tools with { Personalize = value })) return;
            Browse.Personalize = value;
            if (!value) Browse.Heading = "Discover";
            OnPropertyChanged();
        }
    }
    public bool DirectPlay { get => Tools.DirectPlay; set { if (SaveTools(Tools with { DirectPlay = value })) OnPropertyChanged(); } }
    public bool ShowRecent
    {
        get => Tools.ShowRecent;
        set
        {
            if (value == ShowRecent || !SaveTools(Tools with { ShowRecent = value })) return;
            OnPropertyChanged();
            if (!value) Browse.SetRecent([]);
            else _ = PollAsync(true, CancellationToken.None);
        }
    }

    public string SelectedStudio
    {
        get => Tools.StudioBuild == "" ? StudioChoices[0] : Tools.StudioBuild;
        set
        {
            if (value == null || value == SelectedStudio || !StudioChoices.Contains(value)) return;
            if (!SaveTools(Tools with { StudioBuild = value == StudioChoices[0] ? "" : value })) return;
            OnPropertyChanged();
            StudioStatus = Bootstrapper.StudioPath(Tools.StudioBuild) is { } studio ?
                "Studio   ·   " + Path.GetFileName(studio) : "Studio not detected";
        }
    }

    public string SelectedBuild
    {
        get => Tools.PlayerBuild == "" ? BuildChoices[0] : Tools.PlayerBuild;
        set
        {
            if (value == null || value == SelectedBuild || !BuildChoices.Contains(value)) return;
            if (!SaveTools(Tools with { PlayerBuild = value == BuildChoices[0] ? "" : value })) return;
            if (_bootstrapper is Bootstrapper client) client.PreferredBuild = Tools.PlayerBuild;
            OnPropertyChanged();
            Detect();
        }
    }

    [RelayCommand] private void RefreshBuilds()
    {
        try
        {
            Detect();
            var builds = Bootstrapper.Builds(false).Select(Path.GetFileName).OfType<string>().ToArray();
            if (Tools.PlayerBuild.Length != 0 && !builds.Contains(Tools.PlayerBuild))
            {
                SelectedBuild = BuildChoices[0];
                Notice = "The selected build is gone. Astral now follows the newest Player.";
            }
            BuildChoices = ["Newest installed", ..builds];
            StudioChoices = ["Newest installed", ..Bootstrapper.Builds(true).Select(Path.GetFileName).OfType<string>()];
            if (Tools.StudioBuild != "" && !StudioChoices.Contains(Tools.StudioBuild)) SelectedStudio = StudioChoices[0];
            OnPropertyChanged(nameof(StudioChoices));
            OnPropertyChanged(nameof(SelectedStudio));
            StudioStatus = Bootstrapper.StudioPath(Tools.StudioBuild) is { } studio ?
                "Studio   ·   " + Path.GetFileName(studio) : "Studio not detected";
            OnPropertyChanged(nameof(BuildChoices));
            OnPropertyChanged(nameof(SelectedBuild));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Notice = e.Message; }
    }

    [RelayCommand] private Task LoadChannels() => ToolAction(async () =>
    {
        Channels = await Online.ChannelsAsync();
        OnPropertyChanged(nameof(Channels));
    });

    [RelayCommand] private Task LookupChannel() => ToolAction(async () =>
    {
        var channel = ChannelDraft.Trim();
        Release = await Online.ReleaseAsync(channel, StudioTarget);
        SaveTools(Tools with { Channel = channel });
    });

    [RelayCommand] private Task Studio(string action) => ToolAction(async () =>
    {
        var snapshot = Tools;
        await Task.Run(() => Bootstrapper.Studio(_store.Folder, snapshot, action == "restore"));
    }, action == "restore" ? "Studio assets restored." : "Started Studio.");

    [RelayCommand] private Task OpenFolder(string kind) => ToolAction(() =>
    {
        var path = kind switch
        {
            "player" => _player?.Directory,
            "logs" => Path.Combine(Bootstrapper.Root, "logs"),
            "studio" => Bootstrapper.StudioPath(Tools.StudioBuild),
            "mods" => Directory.CreateDirectory(_library.Folder).FullName,
            _ => Directory.CreateDirectory(_store.Folder).FullName
        };
        if (path == null || !Directory.Exists(path)) throw new IOException("That folder isn’t available yet.");
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        return Task.CompletedTask;
    });

    [RelayCommand] private void SaveTitle()
    {
        if (TitleDraft.Trim().Length == 0) TitleDraft = "Astral";
        SaveTools(Tools with { WindowTitle = TitleDraft.Trim() });
    }

    public void SetStyle(string font, int shade, bool custom, bool gradient, bool enable = true)
    {
        if (!SaveTools(Tools with { Font = font, Shade = shade, UseWallpaper = custom, Gradient = gradient })) return;
        if (enable && (custom || gradient)) Artwork = true;
        ThemeChanged?.Invoke();
    }

    public Task BackupFile(string path, bool import) => ToolAction(() =>
    {
        if (!import) PreferenceStore.Export(path, _preferences);
        else
        {
            var next = PreferenceStore.Import(path, _preferences);
            PreferenceStore.Export(Path.Combine(_store.Folder, "before-restore.json"), _preferences);
            if (!Commit(next)) return Task.CompletedTask;
            foreach (var choice in Themes) choice.Selected = choice.Family.Name == next.Scheme;
            if (!ShowRecent) Browse.SetRecent([]);
            Browse.Personalize = Personalize;
            _sessionStart = _credited = 0;
            UpdateClock(Running);
            foreach (var name in new[] { nameof(WindowTitle), nameof(RotateTheme), nameof(PageInTitle), nameof(Tray), nameof(Backdrop), nameof(Acrylic), nameof(AcrylicStrength), nameof(ArtworkShade), nameof(ArtworkTransparency), nameof(MotionBlur), nameof(ConfirmLaunch), nameof(ApplyProfile), nameof(ApplyMods), nameof(Minimize), nameof(ReducedMotion),
                nameof(CheckUpdates), nameof(CurrentTheme), nameof(ThemeIndex), nameof(Artwork), nameof(Highlight),
                nameof(Colours), nameof(Tools), nameof(DirectPlay), nameof(Personalize), nameof(ShowRecent), nameof(TrackTime) })
                OnPropertyChanged(name);
            NotifyAppearance();
        }
        return Task.CompletedTask;
    }, import ? "Backup loaded. Prior preferences saved in the Astral folder." : "Backup saved.");

    private long _sessionStart;
    private long _credited;
    public string SessionTime => Duration(SessionSeconds);
    public string TotalTime => Duration(Tools.Seconds + SessionSeconds - _credited);
    private long SessionSeconds => _sessionStart == 0 ? 0 : (long)Stopwatch.GetElapsedTime(_sessionStart).TotalSeconds;
    private static string Duration(long seconds) => $"{seconds / 3600}h {seconds / 60 % 60:00}m {seconds % 60:00}s";
    public bool TrackTime
    {
        get => Tools.TrackTime;
        set
        {
            if (value == TrackTime) return;
            if (!value) UpdateClock(false);
            if (!SaveTools(Tools with { TrackTime = value })) return;
            UpdateClock(Running);
            OnPropertyChanged();
        }
    }

    public void UpdateClock(bool running)
    {
        if (!TrackTime) return;
        if (running && _sessionStart == 0) _sessionStart = Stopwatch.GetTimestamp();
        var seconds = SessionSeconds;
        if (seconds > _credited && (!running || seconds - _credited >= 60) &&
            SaveTools(Tools with { Seconds = Tools.Seconds + seconds - _credited })) _credited = seconds;
        if (!running) _sessionStart = _credited = 0;
        OnPropertyChanged(nameof(SessionTime));
        OnPropertyChanged(nameof(TotalTime));
    }

    [RelayCommand] private void ResetTime()
    {
        if (!SaveTools(Tools with { Seconds = 0 })) return;
        _sessionStart = _credited = 0;
        UpdateClock(Running);
        OnPropertyChanged(nameof(TotalTime));
    }
}
