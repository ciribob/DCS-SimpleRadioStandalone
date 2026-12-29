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

    public ConcurrentDictionary<Guid, SRClientBase> Clients { get; } = new();

    public static ConnectedClientsSingleton Instance { get; } = new();
    public SRClientBase this[Guid key]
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

    public bool TryRemove(Guid key, out SRClientBase value)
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

    

    public bool TryGetValue(Guid guid, out SRClientBase value)
    {
        return Clients.TryGetValue(guid, out value);
    }

    #region Legacy string-based
    public bool TryGetValue(string key, out SRClientBase value)
    {
        value = null;
        return ShortGuid.TryDecode(key, out var guid) && TryGetValue(guid, out value);
    }

    public bool TryRemove(string key, out SRClientBase value)
    {
        value = null;
        return ShortGuid.TryDecode(key, out var guid) && TryRemove(guid, out value);
    }
    #endregion Legacy string-based
}