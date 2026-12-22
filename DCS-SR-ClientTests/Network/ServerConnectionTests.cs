using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Ciribob.DCS.SimpleRadio.Standalone.Common.Models.NetworkMessage;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.Network;

/// <summary>What the rest of the client sees of the connection, through the message bus.</summary>
[TestClass]
[DoNotParallelize]
public class ServerConnectionTests : IHandle<TCPClientStatusMessage>, IHandle<SRClientUpdateMessage>,
    IHandle<EAMConnectedMessage>, IHandle<EAMDisconnectMessage>, IHandle<ServerSettingsUpdatedMessage>
{
    private readonly ConcurrentQueue<string> _events = new();

    public Task HandleAsync(TCPClientStatusMessage m, CancellationToken _) =>
        Add(m.Connected ? "connected" : "disconnected");

    public Task HandleAsync(SRClientUpdateMessage m, CancellationToken _) => Add($"{m.SrClient.Name} {m.Connected}");
    public Task HandleAsync(EAMConnectedMessage m, CancellationToken _) => Add($"awacs {m.ClientCoalition}");
    public Task HandleAsync(EAMDisconnectMessage m, CancellationToken _) => Add("awacs off");
    public Task HandleAsync(ServerSettingsUpdatedMessage m, CancellationToken _) => Add("settings");

    [TestMethod]
    public async Task TheBusReachesTheServerAndBack()
    {
        var bus = EventBus.Instance;
        bus.SubscribeOnPublishedThread(this);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            await using var client = new SRSClient(CurrentClient.Session);
            var connection = new ServerConnection(client);
            connection.Connect((IPEndPoint)listener.LocalEndpoint);
            using var server = await listener.AcceptTcpClientAsync();
            server.ReceiveTimeout = 5000;
            using var reader = new StreamReader(server.GetStream(), Encoding.UTF8);
            Assert.AreEqual(MessageType.SYNC, Decode(reader.ReadLine()).MsgType);
            WaitFor("connected");

            Send(new NetworkMessage { MsgType = MessageType.SYNC, Clients = [Player("Anna")], ServerSettings = [] });
            WaitFor("Anna True");
            WaitFor("settings");
            Assert.AreEqual("Anna", CurrentClient.Session.Clients.Values.Single().Name);

            CurrentClient.Session.Name = "Me 2";
            await CurrentClient.Session.SendPlayerAsync();
            Assert.AreEqual("Me 2", Decode(reader.ReadLine()).Client.Name);

            await bus.PublishOnBackgroundThreadAsync(new EAMConnectRequestMessage
                { Name = "Overlord", Password = "secret" });
            Assert.AreEqual("secret", Decode(reader.ReadLine()).ExternalAWACSModePassword);
            var answer = Player("Overlord");
            answer.Coalition = 2;
            Send(new NetworkMessage { MsgType = MessageType.EXTERNAL_AWACS_MODE_PASSWORD, Client = answer });
            WaitFor("awacs 2");
            var radios = Decode(reader.ReadLine());
            Assert.AreEqual(MessageType.RADIO_UPDATE, radios.MsgType);
            Assert.AreEqual(2, radios.Client.Coalition);
            Assert.AreEqual("EAM", radios.Client.RadioInfo.unit);

            Send(new NetworkMessage { MsgType = MessageType.CLIENT_DISCONNECT, Client = Player("Anna") });
            WaitFor("Anna False");

            await connection.DisconnectAsync();
            WaitFor("disconnected");
            Assert.IsEmpty(CurrentClient.Session.Clients.Values);

            // nothing listens any more
            Assert.IsFalse(CurrentClient.Session.Player.ExternalAwacsSelected);
            CurrentClient.Session.Name = "Me 3";
            await CurrentClient.Session.SendPlayerAsync();
            Assert.DoesNotContain("Me 3", await reader.ReadToEndAsync());

            void Send(NetworkMessage message) => server.GetStream().Write(Encoding.UTF8.GetBytes(message.Encode()));
        }
        finally
        {
            bus.Unsubscribe(this);
            listener.Stop();
        }
    }

    private void WaitFor(string expected)
    {
        Assert.IsTrue(SpinWait.SpinUntil(() => _events.Any(e => e == expected), 5000),
            $"'{expected}' did not arrive (got: {string.Join(", ", _events)})");
    }

    private Task Add(string text)
    {
        _events.Enqueue(text);
        return Task.CompletedTask;
    }

    private static SRClientBase Player(string name)
    {
        return new SRClientBase
        {
            ClientGuid = "guid-" + name, Name = name, RadioInfo = new PlayerRadioInfoBase(),
            LatLngPosition = new LatLngPosition()
        };
    }
}