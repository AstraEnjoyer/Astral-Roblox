using Astral.Core;
using Astral.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

public sealed partial class MainViewModel
{
    private DiscordPresence? _presence;
    private bool _publishing;
    [ObservableProperty] private bool _sharing;
    [ObservableProperty] private string _applicationId = "";
    [ObservableProperty] private bool _sharePage;
    [ObservableProperty] private bool _shareStudio;
    [ObservableProperty] private bool _shareGame;

    [RelayCommand] private Task ConnectDiscord() => ToolAction(async () =>
    {
        DisconnectDiscord();
        var connection = _presence = new DiscordPresence();
        try
        {
            await connection.ConnectAsync(ApplicationId.Trim());
            if (connection != _presence) return;
            Sharing = true;
            await UpdatePresence();
        }
        catch
        {
            connection.Dispose();
            if (connection == _presence) _presence = null;
            throw;
        }
    });

    [RelayCommand] public void DisconnectDiscord()
    {
        _presence?.Dispose();
        _presence = null;
        Sharing = false;
    }

    public async Task UpdatePresence()
    {
        if (!Sharing || _publishing || _presence is not { } connection) return;
        _publishing = true;
        try
        {
            var details = SharePage ? $"Astral · {PageTitle}" : "Using Astral";
            if (Running)
            {
                details = "Playing Roblox";
                if (ShareGame && ShowRecent && Browse.Recent.FirstOrDefault()?.Name is { Length: > 0 and <= 70 } game)
                    details = $"Roblox · Last played {game}";
            }
            else if (ShareStudio && await Task.Run(() => Bootstrapper.Running("RobloxStudioBeta")))
                details = "Creating in Roblox Studio";
            if (connection == _presence) await connection.UpdateAsync(details);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException
            or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception)
        {
            if (connection != _presence) return;
            DisconnectDiscord();
            Notice = "Discord sharing stopped. Check your desktop app and application ID.";
        }
        finally { _publishing = false; }
    }
}
