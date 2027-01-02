using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;
using SRS.Tests.Support;

namespace SRS.Client.Tests.Connection;

/// <summary>
///     One client connected to a server played by the test. The only code that knows how the client is built, so the
///     tests stay the same when that changes.
/// </summary>
internal sealed class ConnectionDriver : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ServerConnection _tcp;
    private readonly ConnectedClients _clients = new();
    private readonly SyncedServerSettings _settings = new();
    private TcpClient _server;
    private StreamReader _reader;

    public ConnectionDriver(ClientData self)
    {
        _tcp = new ServerConnection(self, _clients, _settings);
        _tcp.StatusChanged += m => Add(m.Connected ? "connected" : "disconnected");
        _tcp.ClientChanged += (client, connected) => Add($"{(connected ? "client" : "gone")} {client.Name}");
        _tcp.ExternalAWACSGranted += side => Add($"awacs {side}");
        _tcp.ExternalAWACSEnded += () => Add("awacs off");
        _tcp.IncompatibleServer += version => Add($"wrong version {version}");
        _settings.Updated += () => Add("settings");
        _listener.Start();
    }

    /// <summary>What the client reported, in order.</summary>
    public ConcurrentQueue<string> Events { get; } = new();

    public ICollection<RemoteClient> Clients => _clients.Values;
    public ServerRules Settings => _settings.Current;
    public string ServerVersion => _settings.ServerVersion;

    public void Connect()
    {
        _tcp.TryConnect((IPEndPoint)_listener.LocalEndpoint);
        _server = _listener.AcceptTcpClient();
        _server.ReceiveTimeout = 5000;
        _reader = new StreamReader(_server.GetStream(), Encoding.UTF8);
    }

    /// <summary>What the client's end of the connection is set to.</summary>
    public int TcpOption(SocketOptionName option)
    {
        var stream = (NetworkStream)typeof(ServerConnection)
            .GetField("_stream", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_tcp)!;
        return (int)stream.Socket.GetSocketOption(SocketOptionLevel.Tcp, option)!;
    }

    public void ConnectToNothing()
    {
        var endpoint = (IPEndPoint)_listener.LocalEndpoint;
        _listener.Stop();
        _tcp.TryConnect(endpoint);
    }

    public NetworkMessage Receive()
    {
        return NetworkMessage.Decode(_reader.ReadLine()!);
    }

    public void Send(NetworkMessage message)
    {
        // Encode always puts in the version of this program
        var version = message.Version;
        var json = message.Encode();
        SendRaw(version == null ? json : json.Replace($"\"{SRSVersion.Protocol}\"", $"\"{version}\""));
    }

    public void SendRaw(string text)
    {
        _server.GetStream().Write(Encoding.UTF8.GetBytes(text.TrimEnd('\n') + "\n"));
    }

    /// <summary>Whether the client closed the connection.</summary>
    public bool ClosedByClient()
    {
        try
        {
            while (_reader.ReadLine() != null)
            {
            }

            return true;
        }
        catch (IOException ex) when (ex.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut })
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    public void WaitForEvent(string expected)
    {
        TestServer.WaitFor(() => Events.Contains(expected), $"'{expected}' (got: {string.Join(", ", Events)})");
    }

    public Task Update(ClientData client, bool full)
    {
        return _tcp.UpdateAsync(client, full);
    }

    public Task UpdateGateway(ClientData client, bool full)
    {
        return _tcp.UpdateGatewayClientAsync(client, full);
    }

    public Task RemoveGateway(ClientData client)
    {
        return _tcp.RemoveGatewayClientAsync(client);
    }

    public Task RequestExternalAWACS(string name, string password)
    {
        return _tcp.RequestExternalAWACSAsync(name, password);
    }

    public Task Disconnect()
    {
        return _tcp.RequestDisconnectAsync();
    }

    public void Dispose()
    {
        _tcp.RequestDisconnectAsync().GetAwaiter().GetResult();
        _server?.Dispose();
        _listener.Stop();
        if (_server != null) WaitForEvent("disconnected");
    }

    private Task Add(string text)
    {
        Events.Enqueue(text);
        return Task.CompletedTask;
    }
}