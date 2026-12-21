using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.NetCoreServer;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

public class SRSClientSession : TcpSession
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly HashSet<IPAddress> _bannedIps;

    // Far more than any real message; stops a connection that never sends a newline from using up the memory
    private const int MaxMessageBytes = 1024 * 1024;

    // The start of a message whose end hasn't arrived yet
    private readonly ArrayBufferWriter<byte> _partialLine = new();

    private string _ip;
    private long _lastFullRadioSent;
    private int _port;

    // Gateway clients this session created. Only this session may update or remove them.
    public ConcurrentDictionary<string, string> GatewayClients { get; set; } = new();

    // Set when the session tried to join with a GUID another session still holds
    public SRClientBase PendingClient { get; set; }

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

        // notice a client that vanished (power, network) in about 45 s; the OS default is two hours
        try
        {
            Socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 30);
            Socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 5);
            Socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
        }
        catch (Exception e)
        {
            Logger.Warn(e, "Unable to set TCP keepalive times");
        }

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

        ((ServerSync)Server).HandleDisconnect(this);
    }

    /// <summary>
    ///     Splits the stream into lines, one JSON message each. This works on bytes, because a read can end in the
    ///     middle of a UTF-8 character.
    /// </summary>
    protected override void OnReceived(byte[] buffer, long offset, long size)
    {
        LastMessageReceived = MonotonicClock.Ticks;

        ReadOnlySpan<byte> received = buffer.AsSpan((int)offset, (int)size);
        int newLine;
        while ((newLine = received.IndexOf((byte)'\n')) >= 0)
        {
            var line = received[..newLine];
            received = received[(newLine + 1)..];

            if (_partialLine.WrittenCount > 0)
            {
                _partialLine.Write(line);
                line = _partialLine.WrittenSpan;
            }

            var message = Decode(line);
            _partialLine.Clear();

            if (message != null) ((ServerSync)Server).HandleMessage(this, message);

            // kicked, banned or rejected: whatever else it sent no longer counts
            if (!IsConnected) return;
        }

        if (_partialLine.WrittenCount + received.Length > MaxMessageBytes)
        {
            Logger.Warn($"Disconnecting {_ip}:{_port} - sent more than {MaxMessageBytes} bytes without ending a message");
            Disconnect();
            return;
        }

        _partialLine.Write(received);
    }

    private static NetworkMessage Decode(ReadOnlySpan<byte> line)
    {
        var json = Encoding.UTF8.GetString(line).Trim();
        if (json.Length == 0) return null;

        try
        {
            return NetworkMessage.Decode(json);
        }
        catch (Exception ex)
        {
            // Can be extremely noisy, use only for debugging!
            // We conditionally check the trace to avoid building a string with a potentially really long message.
            if (Logger.IsTraceEnabled) Logger.Trace(ex, $"Unable to process JSON: \n {json}");
            return null;
        }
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
        var lastSent = new TimeSpan(MonotonicClock.Ticks - LastFullRadioSent);
        return lastSent.TotalSeconds > Constants.CLIENT_UPDATE_INTERVAL_LIMIT - 5;
    }

    public bool ShouldSendMetadataUpdate()
    {
        var lastSent = new TimeSpan(MonotonicClock.Ticks - LastMetaDataSent);
        return lastSent.TotalSeconds > Constants.CLIENT_UPDATE_INTERVAL_LIMIT - 5;
    }
}