using System.ComponentModel;
using System.Text.Json;
using Lumio.Core;
using CommunityToolkit.Mvvm.Input;

namespace Lumio.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    private int _detectionVersion;
    private bool _polling;

    private void Detect()
    {
        ++_detectionVersion;
        ApplyDetection(ReadPlayer());
    }

    private (Player? Player, bool Running, bool Failed) ReadPlayer()
    {
        try { return (_bootstrapper.Detect(), _bootstrapper.IsRunning(), false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            return (null, false, true);
        }
    }

    private void ApplyDetection((Player? Player, bool Running, bool Failed) state)
    {
        Running = state.Running;
        if (!state.Failed) UpdateClock(Running);
        if (_player == state.Player && DetectionFailed == state.Failed) return;
        DetectionFailed = state.Failed;
        _player = state.Player;
        _updateStatus = DetectionFailed ? "Detection failed" : null;
        OnPropertyChanged(nameof(Installed));
        OnPropertyChanged(nameof(TopStatus));
        OnPropertyChanged(nameof(PlayerStatus));
        OnPropertyChanged(nameof(PlayerDetail));
        OnPropertyChanged(nameof(LaunchLabel));
    }

    public async Task PollAsync(bool includeHistory, CancellationToken token)
    {
        if (_polling || !Supported || token.IsCancellationRequested) return;
        _polling = true;
        try
        {
            var version = _detectionVersion;
            var state = await Task.Run(ReadPlayer);
            if (token.IsCancellationRequested || version != _detectionVersion) return;
            var changed = Running != state.Running;
            ApplyDetection(state);
            if (ShowRecent && (includeHistory || changed))
            {
                var recent = await Task.Run(_bootstrapper.RecentPlaces);
                if (ShowRecent && !token.IsCancellationRequested) Browse.SetRecent(recent);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        finally { _polling = false; }
    }

    private void RecordInterest(long id)
    {
        if (!Personalize) return;
        var card = Browse.Recent.Concat(Browse.Catalog).FirstOrDefault(c => c.Game.PlaceId == id);
        if (card == null || card.Flagged) return;
        var genre = Recommendations.Genre(card);
        if (genre.Length > 0)
            Commit(_preferences with { Interests = new[] { genre }.Concat(_preferences.Interests ?? []).Take(16).ToArray() });
    }

    private void OpenGame(long id)
    {
        try
        {
            if (DirectPlay && Installed) JoinGame(id);
            else _bootstrapper.OpenGame(id);
            RecordInterest(id);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            Notice = DirectPlay && Installed
                ? "Could not start Roblox Player. Refresh the installation status and try again."
                : "Could not open this game. Check your default browser.";
        }
    }

    [RelayCommand]
    private void Refresh()
    {
        Notice = null;
        _updateStatus = null;
        Detect();
        OnPropertyChanged(nameof(PlayerStatus));
        Notice ??= DetectionFailed ? "Could not check Roblox Player." : Installed ? "Found Roblox Player · " + PlayerDetail : PlayerDetail;
    }

    [RelayCommand]
    private void Open(Destination destination)
    {
        try { _bootstrapper.Open(destination); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            Notice = "Could not open the link. Check your default browser.";
        }
    }

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private bool _awaitingLaunch;

    [RelayCommand] private void CancelLaunch() => AwaitingLaunch = false;

    [RelayCommand] private Task Launch() => StartLaunch(false);
    [RelayCommand] private Task ApproveLaunch() => StartLaunch(true);

    private async Task StartLaunch(bool approved)
    {
        AwaitingLaunch = false;
        if (Busy) return;
        Notice = null;
        var wasInstalled = Installed;
        Detect();
        if (DetectionFailed || Running)
        {
            Notice = TopStatus;
            return;
        }
        if (wasInstalled != Installed)
        {
            Notice ??= Installed ? "Roblox Player detected. Ready to launch." : "Player is no longer installed.";
            return;
        }
        if (_player == null)
        {
            if (Notice != null) return;
            if (Supported)
            {
                await Install();
                return;
            }
            Open(Destination.Website);
            if (Notice == null)
            {
                Notice = PlayerDetail;
                Commit(_preferences.Log("Opened Roblox website", PlayerStatus));
            }
            return;
        }
        if (ConfirmLaunch && !approved)
        {
            AwaitingLaunch = true;
            return;
        }
        await RunPlayerAction(_player, false);
    }

    [RelayCommand]
    private async Task Install()
    {
        if (Busy || !Supported) return;
        Busy = Installing = true;
        Notice = "Downloading and verifying the official Roblox installer…";
        try
        {
            await _bootstrapper.InstallAsync();
            Detect();
            Notice = Installed ? "Roblox setup finished." : "Refresh once Roblox setup is complete.";
            Commit(_preferences.Log("Ran Roblox setup", PlayerStatus));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidDataException
            or IOException or Win32Exception or UnauthorizedAccessException or InvalidOperationException
            or System.Security.Cryptography.CryptographicException)
        {
            Notice = (e is InvalidDataException ? e.Message : "Roblox setup failed.") +
                " Try Get Roblox in Settings to install from the website.";
            Commit(_preferences.Log("Setup failed", Notice));
        }
        finally { Busy = Installing = false; }
    }

    [RelayCommand]
    private async Task Restore()
    {
        if (!Busy && _player != null) await RunPlayerAction(_player, true);
    }

    private async Task RunPlayerAction(Player player, bool restore)
    {
        Busy = true;
        var profile = _preferences.Current;
        var tools = Tools;
        try
        {
            await Task.Run(() =>
            {
                if (_bootstrapper is Bootstrapper client)
                {
                    client.Configure(player, profile.Graphics, restore ? new Toolkit { ApplyProfile = false } : tools, _store.Folder);
                    if (!restore) client.Start(player);
                }
                else if (restore) _bootstrapper.Restore(player);
                else _bootstrapper.Launch(player, profile.Graphics);
            });
            var title = restore ? "Restored Roblox settings" : "Started Roblox Player";
            Notice = title;
            Commit(_preferences.Log(title, restore ? player.Version : profile.Name));
            if (!restore && Minimize) MinimizeRequested?.Invoke();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
                                  or JsonException or System.Xml.XmlException or Win32Exception or InvalidOperationException)
        {
            Notice = e is JsonException ? "Unreadable settings. Check ClientAppSettings.json and recovery files." : e.Message;
            Commit(_preferences.Log(restore ? "Restore failed" : "Launch failed", Notice));
        }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task CheckVersion()
    {
        if (Busy || _player == null) return;
        Busy = true;
        try
        {
            var latest = await _bootstrapper.GetLatestVersionAsync();
            Detect();
            if (_player == null) return;
            _updateStatus = latest.Equals(_player.Version, StringComparison.OrdinalIgnoreCase)
                ? "Up to date" : "Different from latest release";
            OnPropertyChanged(nameof(PlayerStatus));
            Notice = _updateStatus;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException)
        {
            Notice = "Could not check for updates. Try again later.";
        }
        finally { Busy = false; }
    }
}
