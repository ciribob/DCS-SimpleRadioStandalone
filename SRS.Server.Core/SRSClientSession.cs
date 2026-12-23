using System;
using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NLog;
using SRS.Protocol;
using SRS.Server.Core.NetCoreServer;

namespace SRS.Server.Core;

/// <summary>One TCP connection: turns what arrives into messages.</summary>
internal sealed class SRSClientSession : TcpSession, IClientConnection
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly BanList _bannedIps;
    private readonly ServerEvents _events;

    // Far more than any real message; stops a connection that never sends a newline from using up the memory
    private const int MaxMessageBytes = 1024 * 1024;

    // The start of a message whose end hasn't arrived yet
    private readonly ArrayBufferWriter<byte> _partialLine = new();

    private string _ip;
    private int _port;

    public SRSClientSession(ServerSync server,
        BanList bannedIps, ServerEvents events) : base(server)
    {
        _events = events;
        _bannedIps = bannedIps;
    }

    public ConnectionState State { get; } = new();
    public IPAddress Address => (Socket.RemoteEndPoint as IPEndPoint)?.Address;

    void IClientConnection.Send(string message)
    {
        Send(message);
    }

    void IClientConnection.Disconnect()
    {
        Disconnect();
    }

    protected override void OnConnected()
    {
        var clientIp = (IPEndPoint)Socket.RemoteEndPoint;

        _events.RaiseConnection(new ConnectionEvent(true, clientIp.ToString(), State.ClientGuid));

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
}
