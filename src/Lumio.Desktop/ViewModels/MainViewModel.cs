using Lumio.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Lumio.Desktop.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly PreferenceStore _store;
    private readonly IBootstrapper _bootstrapper;
    private Preferences _preferences = new();
    private Player? _player;
    private string? _updateStatus;

    public MainViewModel(PreferenceStore store, IBootstrapper bootstrapper, IDiscovery? discovery = null, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _store = store;
        _bootstrapper = bootstrapper;
        try { _preferences = store.Load(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Notice = e.Message;
        }
        _library = new(store.Folder);
        _discovery = discovery;
        Browse = new DiscoveryViewModel(discovery, OpenGame, () => Tools.Personalize ? _preferences.Interests ?? [] : [], () => Tools.Shortcuts) { Personalize = Tools.Personalize, Inspect = ShowExperience, SlopMode = _preferences.SlopMode };
        if (_bootstrapper is Bootstrapper client) client.PreferredBuild = Tools.PlayerBuild;
        var links = NavigationItem.Pages.Select(page => new NavigationItem(page, Navigate)).ToArray();
        PrimaryPages = links.Where(link => !NavigationItem.IsFooter(link.Page) && !NavigationItem.Advanced(link.Page)).ToArray();
        AdvancedPages = links.Where(link => NavigationItem.Advanced(link.Page)).ToArray();
        FooterPages = links.Where(link => NavigationItem.IsFooter(link.Page)).ToArray();
        Themes = ThemeFamily.All.Select(family => new ThemeChoice(family, ChooseScheme)
            { Selected = family.Name == _preferences.Scheme }).ToArray();
        if (RotateTheme)
        {
            var families = ThemeFamily.All;
            var current = Array.FindIndex(Themes, choice => choice.Selected);
            ChooseScheme(families[(current + 1) % families.Count].Name);
        }
        Search = new SearchViewModel(this);
        Browse.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(DiscoveryViewModel.SlopMode)) return;
            if (Browse.SlopMode != _preferences.SlopMode && !Commit(_preferences with { SlopMode = Browse.SlopMode }))
            {
                Browse.SlopMode = _preferences.SlopMode;
                return;
            }
            Search.RefreshFilter();
            OnPropertyChanged(nameof(FilteredMatches));
        };
        RebuildChoices();
        Detect();
    }

    public string LumioVersion => $"Version {typeof(MainViewModel).Assembly.GetName().Version?.ToString(3)}";
    public DiscoveryViewModel Browse { get; }
    public SearchViewModel Search { get; }
    public event Action? MinimizeRequested;
    public event Action? ThemeChanged;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Home), nameof(Profiles), nameof(GraphicsPage), nameof(Activity), nameof(About))]
    private Section _page;

    public NavigationItem[] PrimaryPages { get; }
    public NavigationItem[] AdvancedPages { get; }
    public NavigationItem[] FooterPages { get; }

    private Section _returnPage;
    public string PageTitle => ViewingGame ? "Experience" : NavigationItem.Label(Page);
    public bool IsAdvanced => NavigationItem.Advanced(Page);
    public bool InSubmenu => IsAdvanced || Settings;
    // Keep the outgoing rail intact until its slide has completed.
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SubmenuTitle))] private bool _settingsMenu;
    public string SubmenuTitle => SettingsMenu ? "Settings" : "Advanced";
    [ObservableProperty] private bool _playerSection;

    [RelayCommand] private void Back() => Navigate(_returnPage);

    partial void OnPageChanging(Section oldValue, Section newValue)
    {
        CloseExperience();
        if (oldValue != Section.Settings && !NavigationItem.Advanced(oldValue))
            _returnPage = oldValue;
    }

    partial void OnPageChanged(Section value)
    {
        foreach (var item in PrimaryPages.Concat(AdvancedPages).Concat(FooterPages)) item.Selected = item.Page == value;
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(IsAdvanced));
        OnPropertyChanged(nameof(Settings));
        OnPropertyChanged(nameof(InSubmenu));
        if (InSubmenu)
        {
            SettingsMenu = Settings;
            PlayerSection = false;
        }
        PrepareTools(value);
    }

    public bool Home => Page == Section.Home;
    public bool Profiles => Page == Section.Profiles;
    public bool GraphicsPage => Page == Section.Graphics;
    public bool Activity => Page == Section.Activity;
    public bool Settings => Page == Section.Settings;
    public bool About => Page == Section.About;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    private string? _notice;
    public bool HasNotice => Notice != null;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanLaunch))] private bool _busy;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LaunchLabel), nameof(TopStatus))]
    private bool _installing;
    [ObservableProperty] private bool _dark;
    [ObservableProperty] private bool _creating;
    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private ProfileChoice[] _choices = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TopStatus), nameof(LaunchLabel), nameof(CanLaunch), nameof(PlayerStatus))]
    private bool _running;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TopStatus), nameof(CanLaunch))]
    private bool _detectionFailed;

    public string TopStatus => DetectionFailed ? "Roblox · Check failed" : Installing ? "Roblox · Installing" :
        Running ? "Roblox running" : Installed ? "Roblox installed" : Supported ? "Roblox not installed" : "Roblox · Website mode";
    public bool CanLaunch => !Running && !Busy && !DetectionFailed;
    public HighlightChoice[] Colours => HighlightChoice.Palette.Select(c => c with
    {
        Selected = Highlight == c.Value,
        Choose = new RelayCommand(() => SetHighlight(c.Value))
    }).ToArray();
    public ThemeChoice[] Themes { get; }
    public ThemeFamily CurrentTheme => ThemeFamily.All.Single(f => f.Name == _preferences.Scheme);

    public bool Mono => CurrentTheme.Name == ColourScheme.Mono;

    private void ChooseScheme(ColourScheme scheme)
    {
        if (scheme == _preferences.Scheme) return;
        if (!Commit(_preferences with { Scheme = scheme })) return;
        foreach (var choice in Themes) choice.Selected = choice.Family.Name == scheme;
        OnPropertyChanged(nameof(CurrentTheme));
        OnPropertyChanged(nameof(Mono));
        NotifyAppearance();
    }

    public Highlight Highlight => _preferences.Highlight;
    [RelayCommand]
    private void SetHighlight(Highlight colour)
    {
        if (colour == Highlight || !Commit(_preferences with { Highlight = colour })) return;
        OnPropertyChanged(nameof(Highlight));
        OnPropertyChanged(nameof(Colours));
        ThemeChanged?.Invoke();
    }

    public string ActiveRenderer => Renderers[RendererIndex];
    public string ActiveTexture => Textures[TextureIndex];
    public string ActiveAntialiasing => AntialiasingModes[AntialiasingIndex];
    public string ActiveName => _preferences.Current.Name;
    public bool CanDelete => _preferences.Current.Preset == Preset.Custom;
    public ActivityEntry[] History => _preferences.History;
    public bool HasHistory => History.Length > 0;
    public bool CanClearHistory => HasHistory || _preferences.Interests is { Length: > 0 };
    public bool Installed => _player != null;
    public bool Supported => _bootstrapper.SupportsPlayer;
    public string PlayerStatus => Running ? "Roblox running" : _updateStatus ?? (_player != null ? "Ready to launch" :
        Supported ? "Installation required" : "Website mode");
    public string PlayerDetail => _player?.Version ?? (Supported
        ? "Install Roblox from its website, then refresh."
        : "Player launch and graphics settings require Windows.");
    public string LaunchLabel => Running ? "Roblox running" : Installing ? "Running setup…" : _player != null ? "Launch Roblox" : Supported ? "Install Roblox" : "Open Roblox";

    [RelayCommand]
    private void Navigate(Section section)
    {
        CloseExperience();
        Creating = false;
        Page = section;
    }

    [RelayCommand] private void Dismiss() => Notice = null;

    private bool Commit(Preferences next)
    {
        try { _store.Save(next); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Notice = "Could not save Lumio preferences. Check folder permissions.";
            return false;
        }
        var old = _preferences;
        _preferences = next;
        if (old.SlopMode != next.SlopMode) Browse.SlopMode = next.SlopMode;
        if (old.GameShortcut != next.GameShortcut) OnPropertyChanged(nameof(GameShortcut));
        if (old.History != next.History || old.Interests != next.Interests) OnPropertyChanged(nameof(CanClearHistory));
        if (old.History != next.History)
        {
            OnPropertyChanged(nameof(History));
            OnPropertyChanged(nameof(HasHistory));
        }
        if (old.Profiles != next.Profiles || old.Active != next.Active)
        {
            if (Profiles && ProfileFlagsOpen && old.Active != next.Active) BuildGroups();
            RebuildChoices();
            OnPropertyChanged(nameof(ActiveName));
            OnPropertyChanged(nameof(CustomFlags));
            OnPropertyChanged(nameof(MaxQualityMode));
            OnPropertyChanged(nameof(ActiveRenderer));
            OnPropertyChanged(nameof(ActiveTexture));
            OnPropertyChanged(nameof(ActiveAntialiasing));
            OnPropertyChanged(nameof(CanDelete));
            OnPropertyChanged(nameof(TextureIndex));
            OnPropertyChanged(nameof(RendererIndex));
            OnPropertyChanged(nameof(AntialiasingIndex));
            OnPropertyChanged(nameof(GraySky));
            OnPropertyChanged(nameof(HideGrass));
        }
        return true;
    }

    private void RebuildChoices()
    {
        Choices = _preferences.Profiles.Select((profile, i) =>
            new ProfileChoice(profile, i == _preferences.Active, () => SelectProfile(i))).ToArray();

    }

    private void SelectProfile(int index)
    {
        if (index == _preferences.Active) return;
        var next = _preferences with { Active = index };
        Commit(next.Log("Selected profile", next.Current.Name));
    }

    [RelayCommand]
    private void BeginCreate()
    {
        NewName = "";
        Creating = true;
    }

    [RelayCommand] private void CancelCreate() => Creating = false;

    [RelayCommand]
    private void CreateProfile()
    {
        var name = NewName.Trim();
        if (name.Length is 0 or > 24 ||
            _preferences.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Notice = "Choose a unique profile name with 1–24 characters.";
            return;
        }
        var next = _preferences with
        {
            Profiles = [.. _preferences.Profiles, new Profile(name, Preset.Custom, Graphics)],
            Active = _preferences.Profiles.Length
        };
        if (Commit(next.Log("Created profile", name))) Creating = false;
    }

    [RelayCommand]
    private void DeleteProfile()
    {
        if (!CanDelete) return;
        Commit((_preferences with
        {
            Profiles = _preferences.Profiles.Where((_, i) => i != _preferences.Active).ToArray(),
            Active = 0
        }).Log("Deleted profile", ActiveName));
    }

    [RelayCommand]
    private void ResetGraphics() => ChangeGraphics(Profile.Create(_preferences.Current.Preset).Graphics);

    public bool CustomFlags => Graphics.Flags is { Count: > 0 };
    private Graphics Graphics => _preferences.Current.Graphics;
    private void ChangeGraphics(Graphics graphics)
    {
        if (Graphics == graphics) return;
        if (graphics.Flags != null && ReferenceEquals(graphics.Flags, Graphics.Flags))
        {
            // A subsequent change in Graphics takes back just the controls it owns.
            var flags = new Dictionary<string, string>(graphics.Flags);
            foreach (var key in graphics.Flags.Keys)
                if ((graphics.Texture != Graphics.Texture && key.Contains("TextureQuality")) ||
                    (graphics.Renderer != Graphics.Renderer && key.Contains("GraphicsPrefer")) ||
                    (graphics.Antialiasing != Graphics.Antialiasing && key.Contains("MSAA")) ||
                    (graphics.GraySky != Graphics.GraySky && key.Contains("SkyGray")) ||
                    (graphics.HideGrass != Graphics.HideGrass && key.Contains("GrassDistance")))
                    flags.Remove(key);
            graphics = graphics with { Flags = flags.Count == 0 ? null : flags };
        }
        var profiles = _preferences.Profiles.ToArray();
        profiles[_preferences.Active] = _preferences.Current with { Graphics = graphics };
        Commit(_preferences with { Profiles = profiles });
    }

    public string[] Textures { get; } = ["Automatic", "Low", "Medium", "High", "Maximum"];
    public string[] Renderers { get; } = ["Automatic", "Direct3D 11", "Vulkan"];
    public string[] AntialiasingModes { get; } = ["Automatic", "Off", "2× MSAA", "4× MSAA"];
    public bool LightSelected => ThemeIndex == (int)Appearance.Light;
    public bool DarkSelected => ThemeIndex == (int)Appearance.Dark;
    public bool SystemSelected => ThemeIndex == (int)Appearance.System;

    [RelayCommand]
    private void ChooseTheme(Appearance theme) => ThemeIndex = (int)theme;

    public int TextureIndex
    {
        get => (int)Graphics.Texture;
        set { if (value >= 0) ChangeGraphics(Graphics with { Texture = (Texture)value }); }
    }
    public int RendererIndex
    {
        get => (int)Graphics.Renderer;
        set { if (value >= 0) ChangeGraphics(Graphics with { Renderer = (Renderer)value }); }
    }
    public int AntialiasingIndex
    {
        get => (int)Graphics.Antialiasing;
        set { if (value >= 0) ChangeGraphics(Graphics with { Antialiasing = (Antialiasing)value }); }
    }
    public bool GraySky
    {
        get => Graphics.GraySky;
        set => ChangeGraphics(Graphics with { GraySky = value });
    }
    public bool HideGrass
    {
        get => Graphics.HideGrass;
        set => ChangeGraphics(Graphics with { HideGrass = value });
    }
    public bool Minimize
    {
        get => _preferences.Minimize;
        set { if (value != Minimize && Commit(_preferences with { Minimize = value })) OnPropertyChanged(); }
    }
    public bool ReducedMotion
    {
        get => _preferences.ReducedMotion;
        set { if (value != ReducedMotion && Commit(_preferences with { ReducedMotion = value })) OnPropertyChanged(); }
    }
    public int ThemeIndex
    {
        get => (int)_preferences.Theme;
        set
        {
            if (!Enum.IsDefined((Appearance)value) || value == ThemeIndex) return;
            if (!Commit(_preferences with { Theme = (Appearance)value })) return;
            OnPropertyChanged();
            NotifyAppearance();
        }
    }

    private void NotifyAppearance()
    {
        OnPropertyChanged(nameof(LightSelected));
        OnPropertyChanged(nameof(DarkSelected));
        OnPropertyChanged(nameof(SystemSelected));
        ThemeChanged?.Invoke();
    }

    [RelayCommand] private void ToggleTheme() => ThemeIndex = Dark ? 0 : 1;
    [RelayCommand] private void ClearHistory() => Commit(_preferences with { History = [], Interests = [] });
}
