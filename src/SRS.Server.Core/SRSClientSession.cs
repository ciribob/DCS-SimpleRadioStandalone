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
    public IPAddress? Address => (Socket.RemoteEndPoint as IPEndPoint)?.Address;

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
        if (BytesPending + BytesSending <= ClientLimits.WaitingBytes) return base.SendAsync(buffer, offset, size);

        if (Interlocked.Exchange(ref _tooSlow, 1) == 0)
        {
            Logger.Warn($"Disconnecting {_ip}:{_port} - it doesn't read what it is sent");
            // elsewhere: leaving tells all the others, and this may be in the middle of sending to them
            Task.Run(Disconnect);
        }

        return false;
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

        Logger.Warn($"Disconnecting {_ip}:{_port} - sent a message of more than {ClientLimits.MessageBytes} bytes");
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
