using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;
using SRS.Tests.Support;
using static SRS.Protocol.NetworkMessage;

namespace SRS.Client.Tests.Connection;

/// <summary>What a client says to a server, and what it makes of the answers.</summary>
[TestClass]
[DoNotParallelize]
public class ClientConnectionTests
{
    private ConnectionDriver _client;

    [TestInitialize]
    public void Init()
    {
        _client = new ConnectionDriver(Player("me", "Me"));
    }

    [TestCleanup]
    public void Cleanup()
    {
        _client.Dispose();
    }

    [TestMethod]
    public void JoiningGetsTheClientsAndSettings()
    {
        Join(new Dictionary<string, string> { ["LOS_ENABLED"] = "true" }, Player("a", "Anna"), Player("b", "Ben"));

        CollectionAssert.AreEquivalent(new[] { "Anna", "Ben" }, _client.Clients.Select(c => c.Name).ToArray());
        Assert.IsTrue(_client.Settings.LineOfSightEnabled);
        Assert.AreEqual(SRSVersion.Protocol, _client.ServerVersion);
        Assert.AreEqual("connected,client Anna,client Ben,settings", string.Join(",", _client.Events));
    }

    [TestMethod]
    public void AQuietConnectionIsCheckedAfterHalfAMinute() // #270
    {
        Join([]);

        Assert.AreEqual(30, _client.TcpOption(SocketOptionName.TcpKeepAliveTime));
        Assert.AreEqual(5, _client.TcpOption(SocketOptionName.TcpKeepAliveInterval));
        Assert.AreEqual(3, _client.TcpOption(SocketOptionName.TcpKeepAliveRetryCount));
    }

    [TestMethod]
    [DataRow("not a guid")]
    [DataRow(null)]
    public void OnlyTheClientWithAnInvalidIdIsIgnored(string id)
    {
        var odd = Player("odd", "Odd");
        odd.ClientGuid = id;
        Join(new Dictionary<string, string> { ["LOS_ENABLED"] = "true" }, Player("a", "Anna"), odd, Player("b", "Ben"));
        Assert.IsTrue(_client.Settings.LineOfSightEnabled);

        // more often than messages may be unreadable
        for (var i = 0; i < 10; i++) _client.Send(new NetworkMessage { MsgType = MessageType.UPDATE, Client = odd });
        _client.Send(new NetworkMessage { MsgType = MessageType.CLIENT_DISCONNECT, Client = odd });
        Send(MessageType.UPDATE, Player("a", "Anna 2"), "client Anna 2");

        CollectionAssert.AreEquivalent(new[] { "Anna 2", "Ben" }, _client.Clients.Select(c => c.Name).ToArray());
        Assert.AreEqual("connected,client Anna,client Ben,settings,client Anna 2", string.Join(",", _client.Events));
    }

    [TestMethod]
    public void UpdatesChangeTheListedClient()
    {
        Join([], Player("a", "Anna", 251e6));
        var anna = _client.Clients.Single();

        // without radios: they stay
        var moved = Player("a", "Anna 2");
        moved.RadioInfo = null;
        moved.Coalition = 2;
        Send(MessageType.UPDATE, moved, "client Anna 2");
        Assert.AreSame(anna, _client.Clients.Single());
        Assert.AreEqual(2, anna.Coalition);
        Assert.AreEqual(251e6, anna.RadioInfo.radios[1].freq);

        Send(MessageType.RADIO_UPDATE, Player("a", "Anna 3", 260e6), "client Anna 3");
        Assert.AreEqual(260e6, anna.RadioInfo.radios[1].freq);

        Send(MessageType.UPDATE, Player("b", "Ben"), "client Ben");
        Assert.HasCount(2, _client.Clients);

        Send(MessageType.CLIENT_DISCONNECT, Player("b", ""), "gone Ben");
        Assert.HasCount(1, _client.Clients);
    }

    [TestMethod]
    [DataRow(MessageType.VERSION_MISMATCH, "9.9.9.9")]
    [DataRow(MessageType.SYNC, "1.0.0.0")]
    [DataRow(MessageType.SYNC, "abc")]
    public void AnIncompatibleServerIsReportedAndLeft(MessageType type, string version)
    {
        Connect();
        _client.Send(new NetworkMessage
            { MsgType = type, Version = version, Clients = [Player("a", "Anna")], ServerSettings = [] });
        _client.WaitForEvent("disconnected");
        Assert.IsTrue(_client.ClosedByClient());
        Assert.AreEqual($"connected,wrong version {version},disconnected", string.Join(",", _client.Events));
        Assert.HasCount(0, _client.Clients);
    }

    [TestMethod]
    public void AServerWithoutAVersionIsIncompatibleToo() // was known bug #174
    {
        Connect();
        _client.SendRaw("{\"MsgType\":2,\"Clients\":[],\"ServerSettings\":{}}");
        _client.WaitForEvent("disconnected");
        Assert.AreEqual("connected,wrong version unknown,disconnected", string.Join(",", _client.Events));
    }

    [TestMethod]
    public void AFewUnreadableMessagesAreSkippedButNotMany()
    {
        Join([]);
        for (var i = 0; i < 5; i++) _client.SendRaw("{nonsense");
        Send(MessageType.UPDATE, Player("a", "Anna"), "client Anna"); // starts the count again
        for (var i = 0; i < 5; i++) _client.SendRaw("{nonsense");
        Send(MessageType.UPDATE, Player("b", "Ben"), "client Ben");

        for (var i = 0; i < 6; i++) _client.SendRaw("{nonsense");
        _client.WaitForEvent("disconnected");
        Assert.Contains("wrong version unknown", _client.Events);
    }

    [TestMethod]
    public void AnOddAnswerDoesNotKeepTheGamesOut() // was known bug #195
    {
        var radios = string.Join(',', Enumerable.Repeat("{}", 10));
        Join(new Dictionary<string, string> { ["SERVER_EAM_RADIO_PRESET"] = $"[null,{radios}]" }, Player("a", "Anna"));
        Assert.AreEqual("connected,client Anna,settings", string.Join(",", _client.Events));
    }

    [TestMethod]
    public void NoServerIsReportedAsDisconnected()
    {
        _client.ConnectToNothing();
        _client.WaitForEvent("disconnected");
        Assert.AreEqual("disconnected", string.Join(",", _client.Events));
    }

    [TestMethod]
    public void LeavingClearsTheClients()
    {
        Join([], Player("a", "Anna"));
        _client.Disconnect().Wait();
        Assert.IsTrue(_client.ClosedByClient());
        _client.WaitForEvent("disconnected");
        Assert.HasCount(0, _client.Clients);
    }

    [TestMethod]
    public void NothingIsKeptFromTheLastServer() // was known bug #142
    {
        var settings = new SyncedServerSettings();
        settings.Decode(new Dictionary<string, string>
        {
            ["IRL_RADIO_TX"] = "true", ["GLOBAL_LOBBY_FREQUENCIES"] = "248.22",
            ["SERVER_PRESETS"] = """{"arc210":[{"Name":"Tower","Frequency":251.0}]}"""
        });
        Assert.HasCount(1, settings.GetPresetChannels("arc210"));
        Assert.HasCount(1, settings.GlobalFrequencies);

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var next = new ServerConnection(Player("me", "Me"), new ConnectedClients(), settings);
        next.TryConnect((IPEndPoint)listener.LocalEndpoint);
        using var server = listener.AcceptTcpClient();
        TestServer.WaitFor(() => settings.GlobalFrequencies.Count == 0, "a fresh start");
        Assert.HasCount(0, settings.GetPresetChannels("arc210"));
        Assert.IsFalse(settings.Current.RealisticRadioTx);
        next.RequestDisconnectAsync().Wait();
    }

    [TestMethod]
    public void AServerThatClosesTheConnectionIsReported()
    {
        Join([], Player("a", "Anna"));
        _client.Dispose();
        Assert.HasCount(0, _client.Clients);
        _client = new ConnectionDriver(Player("me", "Me"));
    }

    [TestMethod]
    public async Task ExternalAWACSModeIsGrantedOrRefused()
    {
        Join([]);
        await _client.RequestExternalAWACS("Overlord", "secret");
        var request = _client.Receive();
        Assert.AreEqual(MessageType.EXTERNAL_AWACS_MODE_PASSWORD, request.MsgType);
        Assert.AreEqual("Overlord", request.Client.Name);
        Assert.AreEqual("secret", request.ExternalAWACSModePassword);

        var answer = Player("me", "Overlord");
        answer.Coalition = 0;
        Send(MessageType.EXTERNAL_AWACS_MODE_PASSWORD, answer, "awacs off");
        answer.Coalition = 2;
        Send(MessageType.EXTERNAL_AWACS_MODE_PASSWORD, answer, "awacs 2");
    }

    [TestMethod]
    [DataRow("false", true)]
    [DataRow("true", false)]
    public void TurningExternalAWACSModeOffEndsIt(string allowed, bool ends)
    {
        Join([]);
        _client.Send(new NetworkMessage
        {
            MsgType = MessageType.SERVER_SETTINGS,
            ServerSettings = new Dictionary<string, string> { ["EXTERNAL_AWACS_MODE"] = allowed }
        });
        Send(MessageType.UPDATE, Player("a", "Anna"), "client Anna");
        Assert.AreEqual(ends, _client.Events.Contains("awacs off"));
    }

    [TestMethod]
    [DataRow("true")]
    [DataRow("false")]
    public async Task RadioUpdatesAreAlwaysSentAndOthersIfChanged(string positionNeeded)
    {
        Join(new Dictionary<string, string> { ["LOS_ENABLED"] = positionNeeded, ["DISTANCE_ENABLED"] = "false" });
        await _client.Update(Player("me", "Me", 251e6), true);
        var sent = _client.Receive();
        Assert.AreEqual(MessageType.RADIO_UPDATE, sent.MsgType);
        Assert.AreEqual(251e6, sent.Client.RadioInfo.radios[1].freq);
        await _client.Update(Player("me", "Me", 251e6), true);
        Assert.AreEqual(MessageType.RADIO_UPDATE, _client.Receive().MsgType);

        var renamed = Player("me", "Me 2", 251e6);
        await _client.Update(renamed, false);
        sent = _client.Receive();
        Assert.AreEqual(MessageType.UPDATE, sent.MsgType);
        Assert.AreEqual("Me 2", sent.Client.Name);
        Assert.IsNull(sent.Client.RadioInfo);
        await _client.Update(renamed, false);

        await _client.Update(Player("me", "Me 3"), true);
        Assert.AreEqual("Me 3", _client.Receive().Client.Name);
    }

    [TestMethod]
    [DataRow("true")]
    [DataRow("false")]
    public async Task ThePositionIsOnlySentIfTheServerNeedsIt(string needed)
    {
        Join(new Dictionary<string, string> { ["LOS_ENABLED"] = needed, ["DISTANCE_ENABLED"] = "false" });
        var expected = needed == "true" ? 41.5 : 0;

        await _client.Update(Player("me", "Radio"), true);
        await _client.Update(Player("me", "Metadata"), false);
        await _client.UpdateGateway(Player("dummy", "Full"), true);
        await _client.UpdateGateway(Player("dummy", "Part"), false);
        foreach (var name in new[] { "Radio", "Metadata", "Full", "Part" })
        {
            var client = _client.Receive().Client;
            Assert.AreEqual(name, client.Name);
            Assert.AreEqual(expected, client.LatLngPosition.lat, name);
        }
    }

    [TestMethod]
    public async Task AGatewaySpeaksForItsClients()
    {
        Join([]);
        var dummy = Player("dummy", "Dummy", 251e6);
        await _client.UpdateGateway(dummy, true);
        await _client.UpdateGateway(dummy, false);
        await _client.RemoveGateway(dummy);

        foreach (var (type, radios) in new[]
                 {
                     (MessageType.GATEWAY_CLIENT_FULL_UPDATE, true),
                     (MessageType.GATEWAY_CLIENT_METADATA_UPDATE, false),
                     (MessageType.GATEWAY_CLIENT_DISCONNECT, false)
                 })
        {
            var message = _client.Receive();
            Assert.AreEqual(type, message.MsgType);
            Assert.AreEqual(Id("dummy"), message.Client.ClientGuid);
            Assert.IsTrue(message.Client.GatewayClient);
            Assert.AreEqual(radios, message.Client.RadioInfo != null);
        }

        Assert.IsFalse(dummy.GatewayClient, "the caller's client is left alone");
    }

    [TestMethod]
    public async Task MessagesSentAtOnceArriveWhole()
    {
        Join([]);
        var name = new string('x', 200_000); // larger than the socket's buffer
        var sending = Enumerable.Range(0, 40)
            .Select(i => Task.Run(() => _client.UpdateGateway(Player("dummy" + i, name), true))).ToArray();
        var received = Enumerable.Range(0, 40).Select(_ => _client.Receive().Client).ToList();
        await Task.WhenAll(sending);

        Assert.AreEqual(40, received.Select(c => c.ClientGuid).Distinct().Count());
        Assert.IsTrue(received.All(c => c.Name == name));
    }

    private void Connect()
    {
        _client.Connect();
        var sync = _client.Receive();
        Assert.AreEqual(MessageType.SYNC, sync.MsgType);
        Assert.AreEqual(Id("me"), sync.Client.ClientGuid);
        Assert.AreEqual(SRSVersion.Protocol, sync.Version);
        _client.WaitForEvent("connected");
    }

    private void Join(Dictionary<string, string> settings, params ClientData[] clients)
    {
        Connect();
        _client.Send(new NetworkMessage
            { MsgType = MessageType.SYNC, Clients = clients.ToList(), ServerSettings = settings });
        _client.WaitForEvent("settings");
    }

    private void Send(MessageType type, ClientData client, string expectedEvent)
    {
        _client.Send(new NetworkMessage { MsgType = type, Client = client });
        _client.WaitForEvent(expectedEvent);
    }

    private static string Id(string name) => name.PadRight(22, '-');

    private static ClientData Player(string guid, string name, double frequency = 1)
    {
        var client = new ClientData
        {
            ClientGuid = Id(guid), Name = name, Coalition = 1, RadioInfo = new PlayerRadioData(),
            LatLngPosition = new LatLngPosition { lat = 41.5, lng = 42, alt = 1000 }
        };
        client.RadioInfo.radios[1] = new RadioData { freq = frequency, modulation = Modulation.AM };
        return client;
    }
}