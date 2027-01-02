using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Server.Core;
using SRS.Settings;
using SRS.Tests.Support;
using MessageType = SRS.Protocol.NetworkMessage.MessageType;

namespace SRS.Server.Tests;

/// <summary>The server's rules on their own, without sockets. How they work over a network is in the other tests here.</summary>
[TestClass]
public class ClientRulesTests : IClientConnections
{
    private readonly ConcurrentDictionary<string, ServerClient> _clients = new();
    private readonly List<Connection> _connections = [];
    private readonly string _directory = Directory.CreateTempSubdirectory("srs-rules").FullName;
    private readonly List<(NetworkMessage Message, Guid? Except)> _toAll = [];
    private ClientRules _rules;
    private ServerSettingsStore _settings;

    IClientConnection IClientConnections.Find(Guid id)
    {
        return _connections.Find(c => c.Id == id && c.Open);
    }

    void IClientConnections.SendToAll(string message, Guid? except)
    {
        _toAll.Add((NetworkMessage.Decode(message), except));
    }

    [TestInitialize]
    public void Start()
    {
        _settings = new ServerSettingsStore(Path.Combine(_directory, "server.cfg"));
        _settings.Update(s => s with { GatewayAddresses = "10.0.0.1" }); // that of Connect
        _rules = new ClientRules(_clients, this, _settings, new ServerPresets(_directory), new ServerEvents());
    }

    [TestCleanup]
    public void Stop()
    {
        _settings.Dispose();
        Directory.Delete(_directory, true);
    }

    [TestMethod]
    public void OnlyChangesAreAnnounced()
    {
        var (connection, client) = Join("Anna");

        _toAll.Clear();
        Handle(connection, MessageType.RADIO_UPDATE, client); // nobody has been told since joining
        Handle(connection, MessageType.RADIO_UPDATE, client);
        Handle(connection, MessageType.UPDATE, client);
        Assert.AreEqual("RADIO_UPDATE", Announced());

        client.Seat = 1;
        Handle(connection, MessageType.UPDATE, client);
        Assert.AreEqual("RADIO_UPDATE UPDATE", Announced());
        Assert.IsNull(_toAll[^1].Message.Client.RadioInfo);

        client.RadioInfo = new PlayerRadioData { unit = "UH-1H" };
        Handle(connection, MessageType.RADIO_UPDATE, client);
        Assert.AreEqual("RADIO_UPDATE UPDATE RADIO_UPDATE", Announced());
        Assert.AreEqual("UH-1H", _clients[client.ClientGuid].RadioInfo.unit);
    }

    [TestMethod]
    public void WhatTheServerKnowsIsNotOverwrittenByUpdates()
    {
        var (connection, client) = Join("Anna");
        var known = _clients[client.ClientGuid];
        known.Muted = true;

        client.Name = "Anna 2";
        Handle(connection, MessageType.RADIO_UPDATE, client);
        Assert.AreSame(known, _clients[client.ClientGuid]);
        Assert.IsTrue(known.Muted);
        Assert.AreEqual("Anna 2", known.Name);
        Assert.AreEqual(connection.Id, known.Session);
    }

    [TestMethod]
    public void AClientThatNeverSentAPositionCanStillUpdate() // was known bug #147
    {
        var client = RawSRSConnection.NewClient("Anna");
        client.LatLngPosition = null;
        var connection = Connect();
        Handle(connection, MessageType.SYNC, client);

        client.Name = "Anna 2";
        client.LatLngPosition = null;
        Handle(connection, MessageType.UPDATE, client);
        Assert.AreEqual("Anna 2", _clients[client.ClientGuid].Name);
    }

    [TestMethod]
    public void AGatewayClientKeepsItsNewEntity() // was known bug #148
    {
        var (gateway, _) = Join("Gate");
        var person = RawSRSConnection.NewClient("Ben");
        Handle(gateway, MessageType.GATEWAY_CLIENT_FULL_UPDATE, person);
        person.DISEntityId = 7;

        _toAll.Clear();
        Handle(gateway, MessageType.GATEWAY_CLIENT_METADATA_UPDATE, person);
        Handle(gateway, MessageType.GATEWAY_CLIENT_METADATA_UPDATE, person);
        Assert.AreEqual("UPDATE", Announced(), "Told again although nothing changed");
        Assert.AreEqual(7, _toAll[0].Message.Client.DISEntityId);
    }

    [TestMethod]
    public void LeavingTakesTheGatewaysClientsAlong()
    {
        var (_, watcher) = Join("Watcher");
        var (gateway, self) = Join("Gate");
        Handle(gateway, MessageType.GATEWAY_CLIENT_FULL_UPDATE, RawSRSConnection.NewClient("Ben"));
        Handle(gateway, MessageType.GATEWAY_CLIENT_FULL_UPDATE, RawSRSConnection.NewClient("Carl"));

        _toAll.Clear();
        _rules.HandleDisconnect(gateway);
        CollectionAssert.AreEqual(new[] { watcher.ClientGuid }, _clients.Keys.ToArray());
        CollectionAssert.AreEquivalent(new[] { "Gate", "Ben", "Carl" },
            _toAll.Select(sent => sent.Message.Client.Name).ToArray());
        Assert.IsTrue(_toAll.All(sent => sent.Except == gateway.Id && sent.Message.MsgType == MessageType.CLIENT_DISCONNECT));
        Assert.AreEqual(self.ClientGuid, _toAll[0].Message.Client.ClientGuid);
    }

    [TestMethod]
    public void TheSameAddressTakesOverAndAnotherOneWaits()
    {
        var (old, client) = Join("Anna");

        var stranger = Connect("10.0.0.9");
        Handle(stranger, MessageType.SYNC, client);
        Assert.AreEqual(old.Id, _clients[client.ClientGuid].Session);
        Assert.AreEqual(MessageType.SYNC, stranger.Sent.Single().MsgType, "It is answered, but doesn't join");

        var again = Connect();
        Handle(again, MessageType.SYNC, client);
        Assert.IsFalse(old.Open);
        Assert.AreEqual(again.Id, _clients[client.ClientGuid].Session);

        _rules.HandleDisconnect(again);
        Handle(stranger, MessageType.UPDATE, client);
        Assert.AreEqual(stranger.Id, _clients[client.ClientGuid].Session, "Its turn once the GUID is free");
    }

    [TestMethod]
    public void AReconnectedClientIsHeardAtOnce() // was known bug #150
    {
        var (_, client) = Join("Anna");
        // the voice of the new connection can get here before its first message
        var voice = new IPEndPoint(IPAddress.Parse("10.0.0.1"), 4711);
        _clients[client.ClientGuid].VoipPort = voice;

        Handle(Connect(), MessageType.SYNC, client);
        Assert.AreEqual(voice, _clients[client.ClientGuid].VoipPort);
    }

    [TestMethod]
    public void ABadMessageDoesNotHarmOthers() // was known bug #151
    {
        var (connection, client) = Join("Anna");
        var json = new NetworkMessage { MsgType = MessageType.RADIO_UPDATE, Client = client }.Encode();

        // no radios at all: every voice packet looks at them
        var start = json.IndexOf("\"radios\":[", StringComparison.Ordinal);
        var without = json[..start] + "\"radios\":null" + json[(json.IndexOf(']', start) + 1)..];
        _rules.Handle(connection, NetworkMessage.Decode(without));
        Assert.IsNotNull(_clients[client.ClientGuid].RadioInfo.radios);

        // a number that can't be sent on: nobody could join any more
        var endless = json.Replace("\"freq\":1,", "\"freq\":1e999,");
        Assert.AreNotEqual(json, endless);
        Assert.ThrowsExactly<JsonException>(() => NetworkMessage.Decode(endless));
    }

    [TestMethod]
    public void AClientCannotMakeItsDescriptionAsBigAsItLikes() // issue 1051
    {
        var (connection, client) = Join("Anna");
        client.Name = new string('n', 127) + "\U0001F600" + new string('n', 50_000);
        client.RadioInfo.unit = new string('u', 50_000);
        client.RadioInfo.ambient.abType = null;
        client.RadioInfo.radios = Enumerable.Range(0, 5000).Select(i => i == 3 ? null : new RadioData { freq = i }).ToArray();

        _toAll.Clear();
        Handle(connection, MessageType.RADIO_UPDATE, client);
        foreach (var known in new[] { _clients[client.ClientGuid], _toAll.Single().Message.Client })
        {
            Assert.AreEqual(new string('n', 127), known.Name);
            Assert.AreEqual(128, known.RadioInfo.unit.Length);
            Assert.AreEqual("", known.RadioInfo.ambient.abType);
            Assert.HasCount(Constants.MAX_RADIOS, known.RadioInfo.radios);
            Assert.AreEqual(Modulation.DISABLED, known.RadioInfo.radios[3].modulation);
            Assert.AreEqual(4, known.RadioInfo.radios[4].freq);
        }
    }

    [TestMethod]
    public void AGatewayCannotSpeakForEndlessPeople() // issue 1051
    {
        var (gateway, _) = Join("Gate");
        for (var i = 0; i < ClientLimits.GatewayClients + 5; i++)
            _rules.Handle(gateway, new NetworkMessage
                { MsgType = MessageType.GATEWAY_CLIENT_FULL_UPDATE, Client = RawSRSConnection.NewClient("Ben") });
        Assert.HasCount(ClientLimits.GatewayClients + 1, _clients);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("abc")]
    [DataRow("99999999999.0")]
    public void WithoutAReadableVersionAClientHasToGo(string version) // issue 1051
    {
        var connection = Connect();
        _rules.Handle(connection, new NetworkMessage
            { MsgType = MessageType.SYNC, Client = RawSRSConnection.NewClient("Anna"), Version = version });
        Assert.IsFalse(connection.Open);
        Assert.IsEmpty(_clients);
    }

    [TestMethod]
    public void AnAbsurdGuidIsNobody() // issue 1051
    {
        var client = RawSRSConnection.NewClient("Anna");
        client.ClientGuid = new string('g', 1000);
        Handle(Connect(), MessageType.SYNC, client);
        var (gateway, _) = Join("Gate");
        Handle(gateway, MessageType.GATEWAY_CLIENT_FULL_UPDATE, client);
        Assert.HasCount(1, _clients);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SomeoneWhoJoinsIsNotToldOldNewsLast(bool leaves) // was known bug #184
    {
        var (anna, client) = Join("Anna");
        client.RadioInfo = new PlayerRadioData { unit = "UH-1H" };

        // Anna's news comes from another thread, when the list for Ben is written but not sent
        var ben = Connect();
        var order = new ConcurrentQueue<string>();
        Task news = null;
        ben.BeforeSent = () =>
        {
            _toAll.Clear();
            news = Task.Run(() =>
            {
                if (leaves) anna.Disconnect();
                else Handle(anna, MessageType.RADIO_UPDATE, client);
            });
            Thread.Sleep(200);
            order.Enqueue(_toAll.Count == 0 ? "list first" : "news first");
        };
        Handle(ben, MessageType.SYNC, RawSRSConnection.NewClient("Ben"));
        Assert.IsTrue(news.Wait(5000));

        Assert.AreEqual("list first", order.Single());
        Assert.IsTrue(_toAll.Exists(sent => sent.Message.Client.ClientGuid == client.ClientGuid));
    }

    private string Announced()
    {
        return string.Join(' ', _toAll.Select(sent => sent.Message.MsgType));
    }

    private (Connection, ClientData) Join(string name)
    {
        var connection = Connect();
        var client = RawSRSConnection.NewClient(name);
        Handle(connection, MessageType.SYNC, client);
        return (connection, client);
    }

    private Connection Connect(string address = "10.0.0.1")
    {
        var connection = new Connection(IPAddress.Parse(address), closed => _rules.HandleDisconnect(closed));
        _connections.Add(connection);
        return connection;
    }

    private void Handle(Connection connection, MessageType type, ClientData client)
    {
        // as it would arrive: a message of its own
        _rules.Handle(connection, NetworkMessage.Decode(new NetworkMessage { MsgType = type, Client = client }.Encode()));
    }

    [TestMethod]
    [DataRow("127.0.0.1", "", false, true)]
    [DataRow("203.0.113.7", "", false, false)]
    [DataRow("203.0.113.7", "", true, true)]
    [DataRow("203.0.113.7", "203.0.113.0/24", false, true)]
    [DataRow("203.0.113.7", "203.0.113.8", false, false)]
    public void OnlyAllowedAddressesCanBeAGateway(string address, string list, bool everybody, bool allowed)
    {
        _settings.Update(s => s with { GatewayAddresses = list, GatewaysAllowed = everybody });
        var connection = new Connection(IPAddress.Parse(address), c => _rules.HandleDisconnect(c));
        _connections.Add(connection);
        var gateway = RawSRSConnection.NewClient("Gate");
        gateway.Gateway = true;
        var person = RawSRSConnection.NewClient("Ben");

        Handle(connection, MessageType.SYNC, gateway);
        Handle(connection, MessageType.GATEWAY_CLIENT_FULL_UPDATE, person);

        Assert.AreEqual(allowed, _clients[gateway.ClientGuid].Gateway, "hears every side");
        Assert.AreEqual(allowed, _clients.ContainsKey(person.ClientGuid), "speaks for others");

        gateway.Gateway = true;
        Handle(connection, MessageType.UPDATE, gateway);
        Assert.AreEqual(allowed, _clients[gateway.ClientGuid].Gateway, "after an update");
    }

    [TestMethod]
    public void TheSideCanComeFromThePasswordOnly()
    {
        _settings.Update(s => s with
        {
            ExternalAWACSMode = true, ExternalAWACSBluePassword = "blue", ExternalAWACSRedPassword = "red", CoalitionFromPasswordOnly = true
        });
        var (connection, client) = Join("Anna");
        Assert.AreEqual(0, _clients[client.ClientGuid].Coalition, "without a password");

        client.Coalition = 2;
        Handle(connection, MessageType.UPDATE, client);
        Assert.AreEqual(0, _clients[client.ClientGuid].Coalition, "says so itself");

        _rules.Handle(connection, new NetworkMessage
            { MsgType = MessageType.EXTERNAL_AWACS_MODE_PASSWORD, Client = client, ExternalAWACSModePassword = "red", Version = "2.5.0.0" });
        client.Coalition = 2;
        Handle(connection, MessageType.RADIO_UPDATE, client);
        Assert.AreEqual(1, _clients[client.ClientGuid].Coalition, "the password was that of red");

        _toAll.Clear();
        client.Coalition = 0;
        Handle(connection, MessageType.EXTERNAL_AWACS_MODE_DISCONNECT, client);
        Assert.AreEqual(0, _toAll[^1].Message.Client.Coalition, "what the others are told when they leave the mode");

        _settings.Update(s => s with { CoalitionFromPasswordOnly = false });
        client.Coalition = 2;
        Handle(connection, MessageType.UPDATE, client);
        Assert.AreEqual(2, _clients[client.ClientGuid].Coalition, "as always, without the setting");
    }

    [TestMethod]
    public void PasswordsCannotBeTriedOutForever()
    {
        _settings.Update(s => s with { ExternalAWACSMode = true, ExternalAWACSBluePassword = "blue" });
        var (connection, client) = Join("Guesser");
        for (var i = 0; i < ClientLimits.WrongPasswords; i++) Assert.AreEqual(0, Try("guess " + i));
        Assert.AreEqual(0, Try("blue"), "it has to wait now");

        connection = new Connection(IPAddress.Parse("203.0.113.7"), c => _rules.HandleDisconnect(c));
        client = RawSRSConnection.NewClient("Somebody else");
        Handle(connection, MessageType.SYNC, client);
        Assert.AreEqual(2, Try("blue"), "others don't");

        int Try(string password)
        {
            _rules.Handle(connection, new NetworkMessage
                { MsgType = MessageType.EXTERNAL_AWACS_MODE_PASSWORD, Client = client, ExternalAWACSModePassword = password, Version = "2.5.0.0" });
            return connection.Sent[^1].Client.Coalition;
        }
    }

    [TestMethod]
    public void TheLongAnswersAreNotSentOverAndOver()
    {
        var (connection, client) = Join("Anna");
        for (var i = 0; i < 500; i++) Handle(connection, MessageType.SYNC, client);
        Assert.IsTrue(connection.Sent.Count(m => m.MsgType == MessageType.SYNC) <= ClientLimits.AnswerBurst + 5);

        _toAll.Clear();
        for (var i = 0; i < 500; i++) Handle(connection, MessageType.SERVER_SETTINGS, client);
        Assert.IsTrue(_toAll.Count(m => m.Message.MsgType == MessageType.SERVER_SETTINGS) <= ClientLimits.AnswerBurst + 5);
    }

    [TestMethod]
    public void AConnectionThatClosesWhileItsMessageIsHandledLeavesNobodyBehind()
    {
        var late = Connect();
        late.Disconnect();
        Handle(late, MessageType.SYNC, RawSRSConnection.NewClient("Late"));
        Assert.AreEqual(0, _clients.Count, "the client");

        var (gateway, _) = Join("Gate");
        gateway.Disconnect();
        Handle(gateway, MessageType.GATEWAY_CLIENT_FULL_UPDATE, RawSRSConnection.NewClient("Ben"));
        Assert.AreEqual(0, _clients.Count, "one it speaks for");
    }

    [TestMethod]
    public void VoiceIsLimitedToMuchMoreThanSpeech()
    {
        var client = new ServerClient(RawSRSConnection.NewClient("Anna"), Guid.NewGuid(), null);
        var sent = Enumerable.Range(0, 5000).Count(_ => client.Voice.Take());
        Assert.IsTrue(sent is >= ClientLimits.VoiceBurst and < 2000, $"{sent} at once");

        Thread.Sleep(200); // it goes on afterwards
        Assert.IsTrue(client.Voice.Take());
    }

    private sealed class Connection(IPAddress address, Action<Connection> closed) : IClientConnection
    {
        public bool Open { get; private set; } = true;
        public List<NetworkMessage> Sent { get; } = [];
        public Action BeforeSent { get; set; }
        public Guid Id { get; } = Guid.NewGuid();
        public IPAddress Address => address;
        public bool IsOpen => Open;
        public bool IsLocal => IPAddress.IsLoopback(address);
        public ConnectionState State { get; } = new();

        public void Send(string message)
        {
            BeforeSent?.Invoke();
            Sent.Add(NetworkMessage.Decode(message));
        }

        public void SendAndDisconnect(string message)
        {
            Send(message);
            Disconnect();
        }

        public void Disconnect()
        {
            Open = false;
            closed(this);
        }
    }
}
