using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;

/// <summary>Lets every client in, answers their pings, and writes down everything they send.</summary>
public sealed class RecordingServer : IDisposable
{
    private readonly List<TcpClient> _connections = [];
    private TcpListener _tcp;
    private UdpClient _udp;
    private readonly List<NetworkMessage> _messages = [];
    private readonly List<(UDPVoicePacket Packet, double At)> _voice = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public RecordingServer(bool answersVoice = true)
    {
        Listen();
        // or an ICMP answer of a client that is gone ends the loop
        if (OperatingSystem.IsWindows()) _udp.Client.IOControl(-1744830452, [0], null);

        _ = AcceptAsync();
        _ = ListenAsync(answersVoice);
    }

    public IPEndPoint Endpoint { get; private set; }

    /// <summary>Everyone the server says is there.</summary>
    public List<SRClientBase> Others { get; } = [];

    public IReadOnlyList<NetworkMessage> Messages
    {
        get
        {
            lock (_messages)
            {
                return _messages.ToList();
            }
        }
    }

    public IReadOnlyList<(UDPVoicePacket Packet, double At)> Voice
    {
        get
        {
            lock (_voice)
            {
                return _voice.ToList();
            }
        }
    }

    public int Connections
    {
        get
        {
            lock (_connections)
            {
                return _connections.Count;
            }
        }
    }

    public void Dispose()
    {
        _tcp.Stop();
        _udp.Dispose();
        DropEveryone();
    }

    public void DropEveryone()
    {
        lock (_connections)
        {
            _connections.ForEach(connection => connection.Dispose());
            _connections.Clear();
        }
    }

    /// <summary>On a port that is free for both TCP and UDP.</summary>
    private void Listen()
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            Endpoint = new IPEndPoint(IPAddress.Loopback, Random.Shared.Next(20000, 45000));
            _tcp = new TcpListener(Endpoint);
            try
            {
                _tcp.Start();
                _udp = new UdpClient(Endpoint);
                return;
            }
            catch (SocketException)
            {
                _tcp.Stop();
            }
        }

        throw new InvalidOperationException("no free port");
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (true) _ = ReadAsync(await _tcp.AcceptTcpClientAsync());
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task ReadAsync(TcpClient connection)
    {
        lock (_connections)
        {
            _connections.Add(connection);
        }

        try
        {
            var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (await reader.ReadLineAsync() is { } line)
            {
                var message = NetworkMessage.Decode(line);
                lock (_messages)
                {
                    _messages.Add(message);
                }

                if (message.MsgType != NetworkMessage.MessageType.SYNC) continue;
                var answer = new NetworkMessage
                {
                    MsgType = NetworkMessage.MessageType.SYNC, Clients = Others.ToList(),
                    ServerSettings = new Dictionary<string, string>(), Version = message.Version
                };
                await stream.WriteAsync(Encoding.UTF8.GetBytes(answer.Encode()));
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
        }

        lock (_connections)
        {
            _connections.Remove(connection);
        }
    }

    private async Task ListenAsync(bool answers)
    {
        try
        {
            while (true)
            {
                var received = await _udp.ReceiveAsync();
                if (received.Buffer.Length == 22)
                {
                    if (answers) await _udp.SendAsync(received.Buffer, received.RemoteEndPoint);
                    continue;
                }

                lock (_voice)
                {
                    _voice.Add((UDPVoicePacket.DecodeVoicePacket(received.Buffer), _clock.Elapsed.TotalMilliseconds));
                }
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
        }
    }
}