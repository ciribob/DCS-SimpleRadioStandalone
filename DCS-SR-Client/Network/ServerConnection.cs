using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network;

/// <summary>Links this client's session with a server, and both with the windows' message bus.</summary>
public sealed class ServerConnection : IHandle<EAMConnectRequestMessage>, IHandle<EAMDisconnectMessage>,
    IHandle<InstructorModeMessage>
{
    private readonly ClientSession _session = CurrentClient.Session;
    private readonly TCPClientHandler _tcp;

    public ServerConnection(SRClientBase self)
    {
        _tcp = new TCPClientHandler(self, _session.Clients, _session.Server)
        {
            IdleTimeoutSeconds = () => _session.Settings.Current.IdleTimeoutSeconds
        };
        _tcp.StatusChanged += OnStatusChangedAsync;
        _tcp.ClientChanged += (client, connected) =>
            EventBus.Instance.PublishOnBackgroundThreadAsync(new SRClientUpdateMessage(client, connected));
        _tcp.ExternalAwacsGranted += async side =>
        {
            // first: it sets the name the radios are sent with
            await EventBus.Instance.PublishOnUIThreadAsync(new EAMConnectedMessage(side));
            _session.ExternalAwacs.Start(side);
        };
        _tcp.ExternalAwacsEnded += () => EventBus.Instance.PublishOnUIThreadAsync(new EAMDisconnectMessage());
        _tcp.IncompatibleServer += version =>
            EventBus.Instance.PublishOnUIThreadAsync(new InvalidServerVersionMessage(version));
    }

    public Task HandleAsync(EAMConnectRequestMessage message, CancellationToken cancellationToken)
    {
        return _tcp.RequestExternalAwacsAsync(message.Name, message.Password);
    }

    public Task HandleAsync(EAMDisconnectMessage message, CancellationToken cancellationToken)
    {
        _session.ExternalAwacs.Stop();
        return Task.CompletedTask;
    }

    public Task HandleAsync(InstructorModeMessage message, CancellationToken cancellationToken)
    {
        _session.ExternalAwacs.ReplaceRadio(message.RadioId, message.Radio);
        return Task.CompletedTask;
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
        _session.PlayerChanged -= _tcp.UpdateAsync;
        if (status.Connected)
        {
            _session.PlayerChanged += _tcp.UpdateAsync;
            EventBus.Instance.SubscribeOnBackgroundThread(this);
        }
        else
        {
            EventBus.Instance.Unsubscribe(this);
            _session.ExternalAwacs.Stop();
        }

        _session.Player.IsConnected = status.Connected;
        CurrentClient.IsConnectionErrored =
            !status.Connected && status.Error != TCPClientStatusMessage.ErrorCode.USER_DISCONNECTED;
        return EventBus.Instance.PublishOnUIThreadAsync(status);
    }
}