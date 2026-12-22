using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>
///     One client connected to a server played by the test. The only code that knows how the client is built, so the
///     tests stay the same when that changes.
/// </summary>
internal sealed class ConnectionDriver : IHandle<TCPClientStatusMessage>, IHandle<SRClientUpdateMessage>,
    IHandle<EAMConnectedMessage>, IHandle<EAMDisconnectMessage>, IHandle<InvalidServerVersionMessage>,
    IHandle<ServerSettingsUpdatedMessage>, IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly TCPClientHandler _tcp;
    private TcpClient _server;
    private StreamReader _reader;

    public ConnectionDriver(SRClientBase self)
    {
        EventBus.Instance.SubscribeOnPublishedThread(this);
        _tcp = new TCPClientHandler(self.ClientGuid, self);
        _listener.Start();
    }

    /// <summary>What the client reported, in order.</summary>
    public ConcurrentQueue<string> Events { get; } = new();

    public ICollection<SRClientBase> Clients => ConnectedClientsSingleton.Instance.Values;
    public ServerSettings Settings => SyncedServerSettings.Instance.Current;
    public string ServerVersion => SyncedServerSettings.Instance.ServerVersion;

    public void Connect()
    {
        _tcp.TryConnect((IPEndPoint)_listener.LocalEndpoint);
        _server = _listener.AcceptTcpClient();
        _server.ReceiveTimeout = 5000;
        _reader = new StreamReader(_server.GetStream(), Encoding.UTF8);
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
        SendRaw(version == null ? json : json.Replace($"\"{SRSVersion.Current}\"", $"\"{version}\""));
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

    public Task Update(SRClientBase client, bool full)
    {
        return EventBus.Instance.PublishOnCurrentThreadAsync(new UnitUpdateMessage { UnitUpdate = client, FullUpdate = full });
    }

    public Task UpdateGateway(SRClientBase client, bool full)
    {
        return EventBus.Instance.PublishOnCurrentThreadAsync(new GatewayUnitUpdateMessage
            { UnitUpdate = client, FullUpdate = full });
    }

    public Task RemoveGateway(SRClientBase client)
    {
        return EventBus.Instance.PublishOnCurrentThreadAsync(new GatewayUnitDisconnectedMessage { UnitUpdate = client });
    }

    public Task RequestExternalAwacs(string name, string password)
    {
        return EventBus.Instance.PublishOnCurrentThreadAsync(new EAMConnectRequestMessage { Name = name, Password = password });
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
        EventBus.Instance.Unsubscribe(this);
    }

    public Task HandleAsync(TCPClientStatusMessage m, CancellationToken _) => Add(m.Connected ? "connected" : "disconnected");

    public Task HandleAsync(SRClientUpdateMessage m, CancellationToken _) =>
        Add($"{(m.Connected ? "client" : "gone")} {m.SrClient.Name}");

    public Task HandleAsync(EAMConnectedMessage m, CancellationToken _) => Add($"awacs {m.ClientCoalition}");
    public Task HandleAsync(EAMDisconnectMessage m, CancellationToken _) => Add("awacs off");
    public Task HandleAsync(InvalidServerVersionMessage m, CancellationToken _) => Add($"wrong version {m.ServerVersion}");
    public Task HandleAsync(ServerSettingsUpdatedMessage m, CancellationToken _) => Add("settings");

    private Task Add(string text)
    {
        Events.Enqueue(text);
        return Task.CompletedTask;
    }
}
