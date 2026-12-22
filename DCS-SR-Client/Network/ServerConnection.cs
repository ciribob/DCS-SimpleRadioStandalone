using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using NLog;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network;

/// <summary>Links the client with the windows' message bus.</summary>
public sealed class ServerConnection : IHandle<EAMConnectRequestMessage>, IHandle<EAMDisconnectMessage>,
    IHandle<InstructorModeMessage>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ISRSClient _client;

    public ServerConnection(ISRSClient client)
    {
        _client = client;
        _client.Connected += server =>
        {
            CurrentClient.IsConnectionErrored = false;
            EventBus.Instance.SubscribeOnBackgroundThread(this);
            return EventBus.Instance.PublishOnUIThreadAsync(new TCPClientStatusMessage(true, server));
        };
        _client.Disconnected += why =>
        {
            CurrentClient.IsConnectionErrored = why.Reason != SRSDisconnectReason.Requested;
            EventBus.Instance.Unsubscribe(this);
            return EventBus.Instance.PublishOnUIThreadAsync(new TCPClientStatusMessage(false, why.Reason switch
            {
                SRSDisconnectReason.Requested => TCPClientStatusMessage.ErrorCode.USER_DISCONNECTED,
                SRSDisconnectReason.IncompatibleServer => TCPClientStatusMessage.ErrorCode.MISMATCHED_SERVER,
                SRSDisconnectReason.NoConnection => TCPClientStatusMessage.ErrorCode.TIMEOUT,
                _ => TCPClientStatusMessage.ErrorCode.INVALID_SERVER
            }));
        };
        _client.ClientChanged += (other, there) =>
            EventBus.Instance.PublishOnBackgroundThreadAsync(new SRClientUpdateMessage(other, there));
        _client.ExternalAwacsGranted += side => EventBus.Instance.PublishOnUIThreadAsync(new EAMConnectedMessage(side));
        _client.ExternalAwacsEnded += () => EventBus.Instance.PublishOnUIThreadAsync(new EAMDisconnectMessage());
    }

    public Task HandleAsync(EAMConnectRequestMessage message, CancellationToken cancellationToken)
    {
        // the answer comes as a message
        _ = _client.StartExternalAwacsAsync(message.Password, message.Name);
        return Task.CompletedTask;
    }

    public Task HandleAsync(EAMDisconnectMessage message, CancellationToken cancellationToken)
    {
        _client.Session.ExternalAwacs.Stop();
        return Task.CompletedTask;
    }

    public Task HandleAsync(InstructorModeMessage message, CancellationToken cancellationToken)
    {
        _client.Session.ExternalAwacs.ReplaceRadio(message.RadioId, message.Radio);
        return Task.CompletedTask;
    }

    /// <summary>Doesn't wait: how it went comes as a message.</summary>
    public async void Connect(IPEndPoint endpoint)
    {
        try
        {
            await _client.ConnectAsync(endpoint);
        }
        catch (SRSConnectionException ex) when (ex.Disconnect.ServerVersion != null)
        {
            await EventBus.Instance.PublishOnUIThreadAsync(
                new InvalidServerVersionMessage(ex.Disconnect.ServerVersion));
        }
        catch (Exception ex)
        {
            Logger.Info($"Could not connect to {endpoint}: {ex.Message}");
        }
    }

    /// <summary>Done when the windows know about it.</summary>
    public Task DisconnectAsync()
    {
        return _client.DisconnectAsync();
    }
}