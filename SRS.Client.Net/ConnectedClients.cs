using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;

/// <summary>The clients on the server this client is connected to, by their GUID.</summary>
public sealed class ConnectedClients : INotifyPropertyChanged
{
    public ConcurrentDictionary<string, SRClientBase> Clients { get; } = new();

    public SRClientBase this[string key]
    {
        get => Clients[key];
        set
        {
            Clients[key] = value;
            NotifyAll();
        }
    }

    public ICollection<SRClientBase> Values => Clients.Values;
    public int Total => Clients.Count;

    public event PropertyChangedEventHandler PropertyChanged;

    public void NotifyAll()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Total)));
    }

    public bool TryRemove(string key, out SRClientBase value)
    {
        var result = Clients.TryRemove(key, out value);
        if (result) NotifyAll();
        return result;
    }

    public void Clear()
    {
        Clients.Clear();
        NotifyAll();
    }

    public bool TryGetValue(string key, out SRClientBase value)
    {
        return Clients.TryGetValue(key, out value);
    }

    public bool ContainsKey(string key)
    {
        return Clients.ContainsKey(key);
    }
}