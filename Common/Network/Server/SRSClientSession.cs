using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.NetCoreServer;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

public class SRSClientSession : TcpSession
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly HashSet<IPAddress> _bannedIps;

    // What has been received and not yet made into messages
    private readonly IncomingLineBuffer _receiveBuffer = new();

    private string _ip;
    private long _lastFullRadioSent;
    private int _port;

    // Set once the server has decided to close this connection: nothing the client sends from then on is processed
    private volatile bool _closing;

    public ConcurrentDictionary<string, string> GatewayClients { get; set; } = new();

    /// <summary>
    ///     Where the client's TCP connection comes from. Virtual so the tests can stand in for a client without
    ///     opening sockets.
    /// </summary>
    public virtual IPEndPoint RemoteEndPoint => Socket?.RemoteEndPoint as IPEndPoint;

    public SRSClientSession(ServerSync server,
        HashSet<IPAddress> bannedIps) : base(server)
    {
        _bannedIps = bannedIps;
    }

    public long LastMetaDataSent { get; set; }

    public long LastFullRadioSent
    {
        get => _lastFullRadioSent;
        set
        {
            _lastFullRadioSent = value;
            //metadata is always sent with a full update
            LastMetaDataSent = value;
        }
    }

    public long LastMessageReceived { get; set; }

    public string SRSGuid { get; set; }

    protected override void OnConnected()
    {
        var clientIp = (IPEndPoint)Socket.RemoteEndPoint;

        EventBus.Instance.PublishOnBackgroundThreadAsync(new SRSClientStatus
        {
            Connected = true,
            ClientIP = clientIp.ToString(),
            SRSGuid = SRSGuid
        });

        _ip = clientIp.Address.ToString();
        _port = clientIp.Port;

        if (_bannedIps.Contains(clientIp.Address))
        {
            Logger.Warn("Disconnecting Banned Client -  " + clientIp.Address + " " + clientIp.Port);

            Disconnect();
        }
    }

    protected override void OnSent(long sent, long pending)
    {
        // Disconnect slow client with 50MB send buffer
        if (pending > 5e+7)
        {
            Logger.Error("Disconnecting - pending is too large");
            Disconnect();
        }
    }

    protected override void OnDisconnected()
    {
        EventBus.Instance.PublishOnBackgroundThreadAsync(new SRSClientStatus
        {
            Connected = false,
            SRSGuid = SRSGuid,
            ClientIP = $"{_ip}:{_port}"
        });

        _receiveBuffer.Reset();
        ((ServerSync)Server).HandleDisconnect(this);
    }

    private static List<NetworkMessage> GetNetworkMessages(List<string> lines)
    {
        var messages = new List<NetworkMessage>();
        foreach (var message in lines)
        {
            try
            {
                var networkMessage = NetworkMessage.Decode(message.Trim());
                //trim the received part
                messages.Add(networkMessage);
            }
            catch (Exception ex)
            {
                // Can be extremely noisy, use only for debugging!
                // We conditionally check the trace to avoid building a string with a potentially really long message.
                if (Logger.IsTraceEnabled)
                {
                    Logger.Trace(ex, $"Unable to process JSON: \n {message}");
                }
            }
        }

        return messages;
    }

    protected override void OnReceived(byte[] buffer, long offset, long size)
    {
        if (_closing) return;

        var lines = new List<string>();
        if (!_receiveBuffer.TryRead(buffer.AsSpan((int)offset, (int)size), lines))
        {
            DisconnectOversizedMessage();
            return;
        }

        LastMessageReceived = DateTime.Now.Ticks;

        foreach (var s in GetNetworkMessages(lines))
        {
            if (s.MsgType is NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE or NetworkMessage.MessageType.GATEWAY_CLIENT_METADATA_UPDATE
                && ClientLimits.HasUsableGuid(s.Client))
            {
                GatewayClients[s.Client.ClientGuid] = s.Client.ClientGuid;
            }
            ((ServerSync)Server).HandleMessage(this, s);
        }
    }

    /// <summary>
    ///     A line longer than the server accepts: nothing more is read from this client and the connection is closed.
    ///     The warning has nothing the client sent in it.
    /// </summary>
    private void DisconnectOversizedMessage()
    {
        _closing = true;
        _receiveBuffer.Reset();

        if (((ServerSync)Server).OversizedMessageWarnings.TryTake(Environment.TickCount64, out var heldBack))
            Logger.Warn(
                $"Disconnecting client: message longer than {IncomingLineBuffer.MaxLineBytes} bytes - IP {_ip}" +
                (heldBack > 0 ? $" ({heldBack} more since the last warning)" : ""));

        Disconnect();
    }

    protected override void OnTrySendException(Exception ex)
    {
        Logger.Error(ex, "Caught Client Session Exception");
    }

    protected override void OnError(SocketError error)
    {
        Logger.Error($"Caught Socket Error: {error}");
    }

    /**
     * Send a full radio update every 120 seconds if one hasnt been sent
     * This will be triggered by a metadata UPDATE message
     */
    public bool ShouldSendFullRadioUpdate()
    {
        var lastSent = new TimeSpan(DateTime.Now.Ticks - LastFullRadioSent);
        return lastSent.TotalSeconds > Constants.CLIENT_UPDATE_INTERVAL_LIMIT - 5;
    }

    public bool ShouldSendMetadataUpdate()
    {
        var lastSent = new TimeSpan(DateTime.Now.Ticks - LastMetaDataSent);
        return lastSent.TotalSeconds > Constants.CLIENT_UPDATE_INTERVAL_LIMIT - 5;
    }
}