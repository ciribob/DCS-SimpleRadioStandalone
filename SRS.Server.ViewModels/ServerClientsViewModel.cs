using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server.ViewModels;

/// <summary>Everyone on the server. Refresh it about five times a second while it can be seen.</summary>
public sealed class ServerClientsViewModel(SRSServer server, IServerDialogs dialogs)
{
    public ObservableCollection<ServerClientViewModel> Clients { get; } = [];

    /// <summary>Call it on the thread of the user interface.</summary>
    public void Refresh()
    {
        var clients = server.Clients.ToHashSet();
        foreach (var gone in Clients.Where(row => !clients.Contains(row.Client)).ToList()) Clients.Remove(gone);
        foreach (var row in Clients)
        {
            row.Refresh();
            clients.Remove(row.Client);
        }

        foreach (var client in clients) Clients.Add(new ServerClientViewModel(client, server, dialogs));
    }
}

/// <summary>Somebody on the server.</summary>
public sealed partial class ServerClientViewModel : ObservableObject
{
    private static readonly TimeSpan TransmissionEnd = TimeSpan.FromMilliseconds(200);
    private readonly IServerDialogs _dialogs;
    private readonly SRSServer _server;

    /// <summary>0 for spectators, 1 for red, 2 for blue.</summary>
    [ObservableProperty] private int _coalition;

    [ObservableProperty] private bool _isMuted;
    [ObservableProperty] private string _name;

    /// <summary>"---" while they don't transmit.</summary>
    [ObservableProperty] private string _transmitting;

    internal ServerClientViewModel(SRClientBase client, SRSServer server, IServerDialogs dialogs)
    {
        Client = client;
        _server = server;
        _dialogs = dialogs;
        Refresh();
    }

    internal SRClientBase Client { get; }

    internal void Refresh()
    {
        Name = Client.Name;
        Coalition = Client.Coalition;
        IsMuted = Client.Muted;
        Transmitting = DateTime.Now - Client.LastTransmissionReceived < TransmissionEnd
            ? Client.TransmittingFrequency
            : "---";
    }

    [RelayCommand]
    private async Task KickAsync()
    {
        if (await _dialogs.AskToKickAsync(Client.Name)) await Task.Run(() => _server.Kick(Client));
    }

    [RelayCommand]
    private async Task BanAsync()
    {
        if (await _dialogs.AskToBanAsync(Client.Name)) await Task.Run(() => _server.Ban(Client));
    }

    [RelayCommand]
    private void ToggleMute()
    {
        Client.Muted = !Client.Muted;
        IsMuted = Client.Muted;
    }
}