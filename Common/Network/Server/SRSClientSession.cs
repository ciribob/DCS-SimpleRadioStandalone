using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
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

    /// <summary>
    ///     Most that can wait to be sent to one client. A SYNC reply takes about 2 KB per connected client, so this is
    ///     room for over 2000 of them; a single message larger than this still goes out when nothing else waits.
    /// </summary>
    internal const int MaxQueuedBytes = 5 * 1024 * 1024;

    private int _cutForNotReading;

    // What has been received and not yet made into messages
    private readonly IncomingLineBuffer _receiveBuffer = new();

    private string _ip;
    private long _lastFullRadioSent;
    private int _port;

    // Set once the server has decided to close this connection: nothing the client sends from then on is processed
    private volatile bool _closing;

    // Set when the connection has closed, before what the server keeps of it is removed
    private volatile bool _closed;

    internal bool IsClosed => _closed;

    public ConcurrentDictionary<string, string> GatewayClients { get; set; } = new();

    /// <summary>
    ///     The GUID this connection speaks for: the one in its first message about itself. Null until then. Gateway
    ///     messages, which are about the units a gateway carries, do not set it.
    /// </summary>
    internal string BoundGuid { get; set; }

    /// <summary>
    ///     The coalition an External AWACS Mode password gave this connection (0 for a wrong one); null if it has not
    ///     sent one, or has left External AWACS Mode.
    /// </summary>
    internal int? EamCoalition { get; set; }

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
            ((ServerSync)Server).LogRepeated(LogKind.BannedClient, Logger.Warn,
                "Disconnecting Banned Client -  " + clientIp.Address + " " + clientIp.Port);

            Disconnect();
        }
    }

    /// <summary>What waits to be sent to this client.</summary>
    internal virtual long QueuedBytes => BytesPending + BytesSending;

    /// <summary>
    ///     A client that does not read lets what is sent to it pile up, so the queue has a limit, for each client and
    ///     for all of them together (ServerSync). It is looked at before adding to it.
    /// </summary>
    public override bool SendAsync(byte[] buffer, long offset, long size)
    {
        if (_cutForNotReading != 0) return false;

        var queued = QueuedBytes;
        if (queued > 0)
        {
            if (queued + size > MaxQueuedBytes)
            {
                DisconnectSlowClient();
                return false;
            }

            ((ServerSync)Server).CheckTotalQueued();
        }

        return Enqueue(buffer, offset, size);
    }

    /// <summary>Puts the data in the queue. Virtual so the tests can see the limits without a socket.</summary>
    protected virtual bool Enqueue(byte[] buffer, long offset, long size)
    {
        return base.SendAsync(buffer, offset, size);
    }

    /// <summary>
    ///     Closes the connection of a client that is not reading. Done on another thread: the caller may be going
    ///     through all the sessions, and closing one sends to all the others.
    /// </summary>
    internal void DisconnectSlowClient()
    {
        if (Interlocked.Exchange(ref _cutForNotReading, 1) != 0) return;

        _closing = true;
        ((ServerSync)Server).LogRepeated(LogKind.SlowClient, Logger.Warn,
            $"Disconnecting client: too much waiting to be sent to it - IP {_ip}");
        ThreadPool.UnsafeQueueUserWorkItem(session => session.Disconnect(), this, false);
    }

    protected override void OnDisconnected()
    {
        EventBus.Instance.PublishOnBackgroundThreadAsync(new SRSClientStatus
        {
            Connected = false,
            SRSGuid = SRSGuid,
            ClientIP = $"{_ip}:{_port}"
        });

        _closed = true;
        _receiveBuffer.Reset();
        ((ServerSync)Server).HandleDisconnect(this);
    }

    /// <summary>The message in a line, or null if there is none (not JSON, or the JSON "null").</summary>
    private static NetworkMessage GetNetworkMessage(string line)
    {
        line = line.Trim();
        if (line.Length == 0) return null;

        try
        {
            return NetworkMessage.Decode(line);
        }
        catch (Exception ex)
        {
            // Can be extremely noisy, use only for debugging!
            // We conditionally check the trace to avoid building a string with a potentially really long message.
            if (Logger.IsTraceEnabled)
            {
                Logger.Trace(ex, $"Unable to process JSON: \n {line}");
            }

            return null;
        }
    }

    protected override void OnReceived(byte[] buffer, long offset, long size)
    {
        if (_closing) return;

        LastMessageReceived = DateTime.Now.Ticks;

        if (!_receiveBuffer.TryRead(buffer.AsSpan((int)offset, (int)size), HandleLine))
            DisconnectOversizedMessage();
    }

    /// <summary>One message at a time; false once the connection is being closed.</summary>
    private bool HandleLine(string line)
    {
        var message = GetNetworkMessage(line);
        if (message != null)
        {
            ((ServerSync)Server).HandleMessage(this, message);
        }

        return !_closing && !_closed;
    }

    /// <summary>
    ///     A line longer than the server accepts: nothing more is read from this client and the connection is closed.
    ///     The warning has nothing the client sent in it.
    /// </summary>
    private void DisconnectOversizedMessage()
    {
        _closing = true;
        _receiveBuffer.Reset();

        ((ServerSync)Server).LogRepeated(LogKind.OversizedMessage, Logger.Warn,
            $"Disconnecting client: message longer than {IncomingLineBuffer.MaxLineBytes} bytes - IP {_ip}");

        Disconnect();
    }

    protected override void OnTrySendException(Exception ex)
    {
        ((ServerSync)Server).LogRepeated(LogKind.SendError, text => Logger.Error(ex, text),
            "Caught Client Session Exception");
    }

    protected override void OnError(SocketError error)
    {
        ((ServerSync)Server).LogRepeated(LogKind.SocketError, Logger.Error, $"Caught Socket Error: {error}");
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