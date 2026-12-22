using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

/// <summary>The server this program is connected to. It is one client, so there is one.</summary>
public static class CurrentServer
{
    static CurrentServer()
    {
        Settings.Updated += () => EventBus.Instance.PublishOnBackgroundThreadAsync(new ServerSettingsUpdatedMessage());
    }

    public static SyncedServerSettings Settings { get; } = new();
    public static ConnectedClients Clients { get; } = new();
}