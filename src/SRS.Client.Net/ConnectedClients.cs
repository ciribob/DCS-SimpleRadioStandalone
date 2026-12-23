using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace SRS.Client.Net;

/// <summary>The clients on the server this client is connected to, by their GUID.</summary>
public sealed class ConnectedClients : INotifyPropertyChanged
{
    public ConcurrentDictionary<string, RemoteClient> Clients { get; } = new();

    public RemoteClient this[string key]
    {
        get => Clients[key];
        set
        {
            Clients[key] = value;
            NotifyAll();
        }
    }

    public ICollection<RemoteClient> Values => Clients.Values;
    public int Total => Clients.Count;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void NotifyAll()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Total)));
    }

    public bool TryRemove(string key, [MaybeNullWhen(false)] out RemoteClient value)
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

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out RemoteClient value)
    {
        return Clients.TryGetValue(key, out value);
    }

    public bool ContainsKey(string key)
    {
        return Clients.ContainsKey(key);
    }
}