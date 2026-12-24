using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;

public sealed class ConnectedClientsSingleton : PropertyChangedBaseClass
{
    private readonly SyncedServerSettings _serverSettings = SyncedServerSettings.Instance;

    private ConnectedClientsSingleton()
    {

    }

    public ConcurrentDictionary<string, SRClientBase> Clients { get; } = new();

    public static ConnectedClientsSingleton Instance { get; } = new();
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


    public int Total => Clients.Count();

    public void NotifyAll()
    {
        NotifyPropertyChanged(nameof(Total));
    }

    public bool TryRemove(string key, out SRClientBase value)
    {
        var result = Clients.TryRemove(key, out value);
        if (result) NotifyPropertyChanged(nameof(Total));
        return result;
    }

    public void Clear()
    {
        Clients.Clear();
        NotifyPropertyChanged(nameof(Total));
    }

    public bool TryGetValue(string key, out SRClientBase value)
    {
        return Clients.TryGetValue(key, out value);
    }

    public bool TryGetValue(Guid guid, out SRClientBase value)
    {
        return Clients.TryGetValue(ShortGuid.Encode(guid), out value);
    }
}