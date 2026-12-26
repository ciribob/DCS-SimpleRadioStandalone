using System;
using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using SRS.Protocol;
using SRS.Server.Core.NetCoreServer;

namespace SRS.Server.Core;

/// <summary>One TCP connection: turns what arrives into messages.</summary>
internal sealed class SRSClientSession : TcpSession, IClientConnection
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly LogLimiter Repeated = new(Logger);
    private readonly BanList _bannedIps;
    private readonly ServerEvents _events;

    // The start of a message whose end hasn't arrived yet
    private readonly ArrayBufferWriter<byte> _partialLine = new();

    private string? _ip;
    private int _tooSlow;
    private bool _failedBefore;
    private int _port;

    public SRSClientSession(ServerSync server,
        BanList bannedIps, ServerEvents events) : base(server)
    {
        _events = events;
        _bannedIps = bannedIps;
    }

    public ConnectionState State { get; } = new();
    public IPAddress? Address { get; private set; }
    public bool IsOpen => IsConnected;

    // or through the computer's own network address
    public bool IsLocal { get; private set; }

    /// <summary>What is on its way to the client, or waiting for that.</summary>
    public long WaitingBytes => BytesPending + BytesSending;

    // Never waits for the client: one that doesn't read would hold the thread
    void IClientConnection.Send(string message)
    {
        SendAsync(message);
    }

    void IClientConnection.SendAndDisconnect(string message)
    {
        // it has to be on its way before the connection closes, but not at any price
        Socket.SendTimeout = 1000;
        Send(message);
        Disconnect();
    }

    /// <summary>
    ///     Drops a client that doesn't read what it is sent, or everything would pile up here. Looked at before adding
    ///     more, because nothing is ever reported as sent to a client that reads nothing at all.
    /// </summary>
    public override bool SendAsync(byte[] buffer, long offset, long size)
    {
        if (_tooSlow != 0) return false;
        if (WaitingBytes > ClientLimits.WaitingBytes)
        {
            DropTooSlow();
            return false;
        }

        if (WaitingBytes > 0) ((ServerSync)Server).LimitWaiting();
        return base.SendAsync(buffer, offset, size);
    }

    public void DropTooSlow()
    {
        if (Interlocked.Exchange(ref _tooSlow, 1) != 0) return;

        Repeated.Warn("too slow", $"Disconnecting {_ip}:{_port} - it doesn't read what it is sent");
        // elsewhere: leaving tells all the others, and this may be in the middle of sending to them
        Task.Run(Disconnect);
    }

    void IClientConnection.Disconnect()
    {
        Disconnect();
    }

    protected override void OnConnected()
    {
        var clientIp = (IPEndPoint)Socket.RemoteEndPoint!;

        _events.RaiseConnection(new ConnectionEvent(true, clientIp.ToString(), State.ClientGuid));

        _ip = clientIp.Address.ToString();
        _port = clientIp.Port;
        Address = clientIp.Address;
        IsLocal = IPAddress.IsLoopback(clientIp.Address) ||
                  clientIp.Address.Equals((Socket.LocalEndPoint as IPEndPoint)?.Address);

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
            Repeated.Warn("banned", "Disconnecting Banned Client -  " + clientIp.Address + " " + clientIp.Port);

            Disconnect();
        }
        else if (!((ServerSync)Server).HasRoomFor(this, clientIp.Address))
        {
            Repeated.Warn("not joined", $"Disconnecting {clientIp}: too many connections from there that haven't joined");

            Disconnect();
        }
    }

    protected override void OnDisconnected()
    {
        _events.RaiseConnection(new ConnectionEvent(false, $"{_ip}:{_port}", State.ClientGuid));

        ((ServerSync)Server).HandleDisconnect(this);
    }

    /// <summary>
    ///     Splits the stream into lines, one JSON message each. This works on bytes, because a read can end in the
    ///     middle of a UTF-8 character.
    /// </summary>
    protected override void OnReceived(byte[] buffer, long offset, long size)
    {
        ReadOnlySpan<byte> received = buffer.AsSpan((int)offset, (int)size);
        int newLine;
        while ((newLine = received.IndexOf((byte)'\n')) >= 0)
        {
            var line = received[..newLine];
            received = received[(newLine + 1)..];
            if (IsTooLong(line)) return;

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

        if (!IsTooLong(received)) _partialLine.Write(received);
    }

    private bool IsTooLong(ReadOnlySpan<byte> more)
    {
        if (_partialLine.WrittenCount + more.Length <= ClientLimits.MessageBytes) return false;

        Repeated.Warn("too long", $"Disconnecting {_ip}:{_port} - sent a message of more than {ClientLimits.MessageBytes} bytes");
        Disconnect();
        return true;
    }

    /// <summary>A message that can't be handled: worth one error, but not one for each time it is sent.</summary>
    public void Failed(Exception ex)
    {
        Logger.Log(_failedBefore ? LogLevel.Debug : LogLevel.Error, ex, $"Exception handling a message from {_ip}:{_port}");
        _failedBefore = true;
    }

    private static NetworkMessage? Decode(ReadOnlySpan<byte> line)
    {
        var json = Encoding.UTF8.GetString(line).Trim();
        if (json.Length == 0) return null;

        try
        {
            return NetworkMessage.Decode(json);
        }
        catch (Exception ex)
        {
            // Can be extremely noisy, use only for debugging! Without the message, which may have a password in it
            Logger.Trace(ex, "Unable to process JSON of {0} characters", json.Length);
            return null;
        }
    }

    protected override void OnTrySendException(Exception ex)
    {
        Repeated.Write(LogLevel.Error, "sending", "Caught Client Session Exception", ex);
    }

    protected override void OnError(SocketError error)
    {
        Repeated.Write(LogLevel.Error, "socket", $"Caught Socket Error: {error}");
    }
}
