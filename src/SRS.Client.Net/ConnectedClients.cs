using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using SRS.Protocol;

namespace SRS.Client.Net;

/// <summary>The clients on the server this client is connected to, by their GUID. Nobody has an id that isn't a ShortGuid.</summary>
public sealed class ConnectedClients : INotifyPropertyChanged
{
    public ConcurrentDictionary<Guid, RemoteClient> Clients { get; } = new();

    public RemoteClient this[string key]
    {
        get => this[ShortGuid.Decode(key)];
        set => this[ShortGuid.Decode(key)] = value;
    }

    public RemoteClient this[Guid key]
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
        value = null;
        if (!ShortGuid.TryDecode(key, out var guid) || !Clients.TryRemove(guid, out value)) return false;

        NotifyAll();
        return true;
    }

    public void Clear()
    {
        Clients.Clear();
        NotifyAll();
    }

    public bool TryGetValue(string? key, [MaybeNullWhen(false)] out RemoteClient value)
    {
        value = null;
        return ShortGuid.TryDecode(key, out var guid) && Clients.TryGetValue(guid, out value);
    }

    public bool TryGetValue(Guid key, [MaybeNullWhen(false)] out RemoteClient value)
    {
        return Clients.TryGetValue(key, out value);
    }

    public bool ContainsKey(string key)
    {
        return ShortGuid.TryDecode(key, out var guid) && Clients.ContainsKey(guid);
    }
}