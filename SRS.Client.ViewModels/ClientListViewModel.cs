using System.Collections.ObjectModel;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>Everyone on the server, by side and name.</summary>
public sealed class ClientListViewModel
{
    private readonly ClientSession _session;

    public ClientListViewModel(ClientSession session)
    {
        _session = session;
        Refresh();
    }

    public ObservableCollection<ClientListItem> Clients { get; } = [];

    /// <summary>Call it on the thread of the user interface.</summary>
    public void Refresh()
    {
        var clients = _session.Clients.Values.OrderByDescending(client => client.Coalition)
            .ThenBy(client => client.Name.ToLower()).ToList();

        // the same people: leave the rows alone, so that the list doesn't jump back to the top
        if (clients.Select(client => client.ClientGuid).SequenceEqual(Clients.Select(item => item.Guid)))
        {
            for (var i = 0; i < clients.Count; i++) Clients[i].Update(clients[i]);
            return;
        }

        Clients.Clear();
        foreach (var client in clients) Clients.Add(new ClientListItem(_session, client));
    }
}

public sealed partial class ClientListItem : ObservableObject
{
    private readonly ClientSession _session;
    [ObservableProperty] private int _coalition;
    [ObservableProperty] private bool _isMuted;
    [ObservableProperty] private string _name;

    /// <summary>R for those who allow others to record them.</summary>
    [ObservableProperty] private string _recording;

    internal ClientListItem(ClientSession session, SRClientBase client)
    {
        _session = session;
        Guid = client.ClientGuid;
        Update(client);
    }

    public string Guid { get; }

    internal void Update(SRClientBase client)
    {
        Name = client.Name;
        Coalition = client.Coalition;
        Recording = client.AllowRecordingStatus;
        IsMuted = client.Muted;
    }

    [RelayCommand]
    private void ToggleMute()
    {
        if (Guid == _session.Guid || !_session.Clients.TryGetValue(Guid, out var client)) return;

        client.Muted = !client.Muted;
        IsMuted = client.Muted;
    }
}