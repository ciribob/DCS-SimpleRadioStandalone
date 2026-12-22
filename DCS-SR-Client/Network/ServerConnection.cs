using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network;

/// <summary>Links the connection to the server with this program's message bus.</summary>
public sealed class ServerConnection : IHandle<UnitUpdateMessage>, IHandle<EAMConnectRequestMessage>
{
    private readonly TCPClientHandler _tcp;

    public ServerConnection(SRClientBase self)
    {
        _tcp = new TCPClientHandler(self, CurrentServer.Clients, CurrentServer.Settings)
        {
            IdleTimeoutSeconds = () => ClientSettingsStore.Instance.Current.IdleTimeoutSeconds
        };
        _tcp.StatusChanged += OnStatusChangedAsync;
        _tcp.ClientChanged += (client, connected) =>
            EventBus.Instance.PublishOnBackgroundThreadAsync(new SRClientUpdateMessage(client, connected));
        _tcp.ExternalAwacsGranted += side => EventBus.Instance.PublishOnUIThreadAsync(new EAMConnectedMessage(side));
        _tcp.ExternalAwacsEnded += () => EventBus.Instance.PublishOnUIThreadAsync(new EAMDisconnectMessage());
        _tcp.IncompatibleServer += version =>
            EventBus.Instance.PublishOnUIThreadAsync(new InvalidServerVersionMessage(version));
    }

    public Task HandleAsync(EAMConnectRequestMessage message, CancellationToken cancellationToken)
    {
        return _tcp.RequestExternalAwacsAsync(message.Name, message.Password);
    }

    public Task HandleAsync(UnitUpdateMessage message, CancellationToken cancellationToken)
    {
        return _tcp.UpdateAsync(message.UnitUpdate, message.FullUpdate);
    }

    public void Connect(IPEndPoint endpoint)
    {
        _tcp.TryConnect(endpoint);
    }

    public Task DisconnectAsync()
    {
        return _tcp.RequestDisconnectAsync();
    }

    private Task OnStatusChangedAsync(TCPClientStatusMessage status)
    {
        if (status.Connected) EventBus.Instance.SubscribeOnBackgroundThread(this);
        else EventBus.Instance.Unsubscribe(this);
        return EventBus.Instance.PublishOnUIThreadAsync(status);
    }
}