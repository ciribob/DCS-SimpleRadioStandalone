using System;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server.ViewModels;

/// <summary>The main window of a server. Refresh it several times a second: what is typed is saved by that too.</summary>
public sealed partial class ServerViewModel : ObservableObject
{
    private readonly IServerDialogs _dialogs;
    private readonly SRSServer _server;
    private readonly ISettingsStore<ServerSettings> _settings;
    private readonly IUpdates _updates;

    [ObservableProperty] private int _clientCount;
    [ObservableProperty] private bool _isRunning;

    public ServerViewModel(SRSServer server, ISettingsStore<ServerSettings> settings, IServerDialogs dialogs,
        IUpdates updates)
    {
        _server = server;
        _settings = settings;
        _dialogs = dialogs;
        _updates = updates;
        Clients = new ServerClientsViewModel(server, dialogs);
        Settings = new ServerSettingsViewModel(settings);
        Refresh();
    }

    public ServerClientsViewModel Clients { get; }
    public ServerSettingsViewModel Settings { get; }
    public int Port => _settings.Current.Port;

    public void Refresh()
    {
        IsRunning = _server.IsRunning;
        ClientCount = _server.Clients.Count;
        Settings.Refresh();
    }

    /// <summary>Tells the user if the server can't start.</summary>
    /// <returns>Whether it runs.</returns>
    public async Task<bool> StartAsync()
    {
        try
        {
            await Task.Run(_server.Start);
        }
        catch (Exception ex)
        {
            // the server has logged it
            await _dialogs.ShowStartFailedAsync(ex.Message, Port);
        }

        Refresh();
        return IsRunning;
    }

    /// <summary>Offers a new release, if there is one. Don't wait for it: it can take several seconds.</summary>
    public async Task CheckForUpdateAsync()
    {
        if (await UpdateOffer.MakeAsync(_updates, _settings.Current.CheckForBetaUpdates, _dialogs) is { } page)
            _dialogs.Open(page);
    }

    /// <summary>The program ends. Saves what was typed last.</summary>
    public void Close()
    {
        Settings.Save();
        _server.Stop();
    }

    [RelayCommand]
    private async Task StartStopAsync()
    {
        if (_server.IsRunning)
        {
            await Task.Run(_server.Stop);
            Refresh();
        }
        else
        {
            await StartAsync();
        }
    }
}