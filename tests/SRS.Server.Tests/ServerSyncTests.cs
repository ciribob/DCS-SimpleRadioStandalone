using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Server.Core;
using SRS.Tests.Support;
using static SRS.Protocol.NetworkMessage;

namespace SRS.Server.Tests;

/// <summary>
///     The server's TCP sync protocol, driven over raw TCP so the tests send exactly what any client could.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public class ServerSyncTests
{
    [ClassInitialize]
    public static void Start(TestContext _)
    {
        TestServer.EnsureStarted();
    }

    [TestMethod]
    public void JoiningReturnsClientListAndSettingsAndAnnouncesTheNewClient()
    {
        using var watcher = new RawSRSConnection();
        var watcherClient = watcher.Join("Watcher");

        using var joiner = new RawSRSConnection();
        var client = RawSRSConnection.NewClient("Joiner");
        joiner.Send(new NetworkMessage { MsgType = MessageType.SYNC, Client = client, Version = "2.4.1.0" });

        var reply = joiner.WaitFor(m => m.MsgType == MessageType.SYNC, "SYNC reply");
        Assert.IsNotNull(reply.ServerSettings);
        Assert.IsFalse(string.IsNullOrEmpty(reply.Version), "server version in SYNC");
        Assert.IsTrue(reply.Clients.Any(c => c.ClientGuid == watcherClient.ClientGuid), "existing client listed");
        Assert.IsTrue(reply.Clients.Any(c => c.ClientGuid == client.ClientGuid), "joiner listed too");

        var announce = watcher.WaitFor(m => m.MsgType == MessageType.RADIO_UPDATE
                                            && m.Client?.ClientGuid == client.ClientGuid,
            "RADIO_UPDATE for the joiner");
        Assert.AreEqual(251e6, announce.Client.RadioInfo.radios[1].freq);
        Assert.IsTrue(TestServer.Clients.ContainsKey(client.ClientGuid));
    }

    /// <summary>
    ///     The list of all clients is long, and only sent when someone joins. Its buffer stayed for as long as they were
    ///     connected, for every player.
    /// </summary>
    [TestMethod]
    public void TheListOfClientsDoesNotStayInMemoryForEveryPlayer() // was known bug #223
    {
        using var server = new OwnServer();
        var clients = (ConcurrentDictionary<string, ServerClient>)Private(server.Server, "_clients");
        for (var i = 0; i < 100; i++)
        {
            var other = RawSRSConnection.NewClient("Other " + i);
            clients[other.ClientGuid] = new ServerClient(other, Guid.NewGuid(), null);
        }

        using var joiner = server.Connect();
        var client = joiner.Join("Joiner");
        Assert.IsTrue(joiner.Lines().Any(l => l.Length > 64 * 1024), "the list has to be long for this test");

        var session = ((ServerSync)Private(server.Server, "_serverSync")).FindSession(clients[client.ClientGuid].Session);
        TestServer.WaitFor(() => session.SendBufferCapacity <= 128 * 1024, "the server to let go of the list");
        Assert.AreEqual(101, joiner.WaitFor(m => m.MsgType == MessageType.SYNC, "the list").Clients.Count);
    }

    private static object Private(object of, string field)
    {
        return of.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(of);
    }

    [TestMethod]
    public void UnversionedClientIsDisconnected()
    {
        using var c = new RawSRSConnection();
        var client = RawSRSConnection.NewClient("NoVersion");
        c.Send(new NetworkMessage { MsgType = MessageType.SYNC, Client = client, Version = null });

        TestServer.WaitFor(() => c.Closed, "the server to close the connection");
        Assert.IsFalse(TestServer.Clients.ContainsKey(client.ClientGuid));
    }

    [TestMethod]
    public void OldClientGetsVersionMismatchAndIsDisconnected()
    {
        using var c = new RawSRSConnection();
        var client = RawSRSConnection.NewClient("OldVersion");
        c.Send(new NetworkMessage { MsgType = MessageType.SYNC, Client = client, Version = "1.8.0.0" });

        c.WaitFor(m => m.MsgType == MessageType.VERSION_MISMATCH, "VERSION_MISMATCH");
        TestServer.WaitFor(() => c.Closed, "the server to close the connection");
        Assert.IsFalse(TestServer.Clients.ContainsKey(client.ClientGuid));
    }

    [TestMethod]
    public void RejectedClientIsNotAnnounced() // was known bug #20
    {
        using var watcher = new RawSRSConnection();
        watcher.Join("Watcher2");

        using var c = new RawSRSConnection();
        var client = RawSRSConnection.NewClient("Rejected");
        c.Send(new NetworkMessage { MsgType = MessageType.SYNC, Client = client, Version = "1.8.0.0" });

        TestServer.WaitFor(() => c.Closed, "the server to close the connection");
        Assert.IsFalse(watcher.Saw(m => m.Client?.ClientGuid == client.ClientGuid, 500));
    }
    [TestMethod]
    public void ExternalAWACSPasswordsSetCoalition()
    {
        TestServer.Settings.Update(s => s with
        {
            ExternalAWACSMode = true, ExternalAWACSBluePassword = "blue-pw", ExternalAWACSRedPassword = "red-pw"
        });
        try
        {
            foreach (var (pw, expected) in new[] { ("blue-pw", 2), ("red-pw", 1), ("wrong", 0), ("", 0) })
            {
                using var c = new RawSRSConnection();
                var client = c.Join("EAM " + pw, 0);
                c.Send(new NetworkMessage
                {
                    MsgType = MessageType.EXTERNAL_AWACS_MODE_PASSWORD, Client = client,
                    ExternalAWACSModePassword = pw, Version = "2.4.1.0",
                });
                var reply = c.WaitFor(m => m.MsgType == MessageType.EXTERNAL_AWACS_MODE_PASSWORD, "EAM reply");
                Assert.AreEqual(expected, reply.Client.Coalition, $"password '{pw}'");
                Assert.AreEqual(expected, TestServer.Clients[client.ClientGuid].Coalition);
            }
        }
        finally
        {
            TestServer.Settings.Update(s => s with { ExternalAWACSMode = false });
        }
    }

    [TestMethod]
    public void ChangedSettingsAreSentToConnectedClients() // frequencies weren't in 2.4.1.0, was known bug #39
    {
        using var c = new RawSRSConnection();
        c.Join("Settings listener");
        var before = TestServer.Settings.Current;
        TestServer.Settings.Update(s => s with { GlobalLobbyFrequencies = "130.5" });
        try
        {
            c.WaitFor(m => m.ServerSettings != null &&
                           m.ServerSettings["GLOBAL_LOBBY_FREQUENCIES"] == "130.5", "the new frequencies");
        }
        finally
        {
            TestServer.Settings.Update(_ => before);
        }
    }

    // ---- a session can only act for itself (was known bugs #21 and #22) ----

    private static NetworkMessage Msg(MessageType type, ClientData client)
    {
        return new NetworkMessage
        {
            MsgType = type, Client = client, Version = "2.4.1.0", ExternalAWACSModePassword = "wrong",
        };
    }

    private static ClientData Forged(ClientData victim)
    {
        var forged = RawSRSConnection.NewClient("Hijacked", 1);
        forged.ClientGuid = victim.ClientGuid;
        return forged;
    }

    private static void AssertUntouched(ClientData victim, string by)
    {
        Assert.IsTrue(TestServer.Clients.TryGetValue(victim.ClientGuid, out var now), $"removed by {by}");
        Assert.AreEqual(victim.Name, now.Name, $"renamed by {by}");
        Assert.AreEqual(victim.Coalition, now.Coalition, $"coalition changed by {by}");
    }

    /// <summary>The server handles a connection's messages in order, so once this returns, earlier ones are done.</summary>
    private static void Flush(RawSRSConnection connection, ClientData self)
    {
        self.Name = "Flush " + Guid.NewGuid().ToString("N")[..8];
        connection.Send(Msg(MessageType.UPDATE, self));
        TestServer.WaitFor(() => TestServer.Clients[self.ClientGuid].Name == self.Name, "own update to apply");
    }

    [TestMethod]
    [DataRow(MessageType.UPDATE)]
    [DataRow(MessageType.RADIO_UPDATE)]
    [DataRow(MessageType.SYNC)]
    [DataRow(MessageType.EXTERNAL_AWACS_MODE_PASSWORD)]
    [DataRow(MessageType.EXTERNAL_AWACS_MODE_DISCONNECT)]
    [DataRow(MessageType.GATEWAY_CLIENT_FULL_UPDATE)]
    [DataRow(MessageType.GATEWAY_CLIENT_METADATA_UPDATE)]
    [DataRow(MessageType.GATEWAY_CLIENT_DISCONNECT)]
    public void AJoinedClientCannotTouchAnotherClient(MessageType type)
    {
        using var victimConn = new RawSRSConnection();
        var victim = victimConn.Join("Victim");

        using (var attacker = new RawSRSConnection())
        {
            var self = attacker.Join("Attacker", 1);
            attacker.Send(Msg(type, Forged(victim)));
            Flush(attacker, self);
            AssertUntouched(victim, type.ToString());
            Assert.IsFalse(victimConn.Saw(m => m.Client?.ClientGuid == victim.ClientGuid
                                               && (m.MsgType == MessageType.CLIENT_DISCONNECT
                                                   || m.Client.Name == "Hijacked"), 200), "forgery broadcast");
        }

        // nor may the attacker leaving take the victim with it
        System.Threading.Thread.Sleep(200);
        AssertUntouched(victim, type + " then disconnecting");
    }

    [TestMethod]
    [DataRow(MessageType.GATEWAY_CLIENT_FULL_UPDATE)]
    [DataRow(MessageType.GATEWAY_CLIENT_METADATA_UPDATE)]
    [DataRow(MessageType.GATEWAY_CLIENT_DISCONNECT)]
    public void AConnectionThatNeverJoinedCannotUseGatewayMessages(MessageType type)
    {
        using var victimConn = new RawSRSConnection();
        var victim = victimConn.Join("Victim");
        var dummy = RawSRSConnection.NewClient("Dummy");

        using var attacker = new RawSRSConnection();
        attacker.Send(Msg(type, Forged(victim)));
        attacker.Send(Msg(type, dummy));
        attacker.Join("LateJoin");

        AssertUntouched(victim, type.ToString());
        Assert.IsFalse(TestServer.Clients.ContainsKey(dummy.ClientGuid));
    }

    [TestMethod]
    public void AGatewayManagesItsOwnClientsButNotAnotherGateways()
    {
        using var other = new RawSRSConnection();
        var otherSelf = other.Join("Gateway B");
        var dummy = RawSRSConnection.NewClient("Dummy");
        var second = RawSRSConnection.NewClient("Second");

        using (var gateway = new RawSRSConnection())
        {
            var self = gateway.Join("Gateway A");
            gateway.Send(Msg(MessageType.GATEWAY_CLIENT_FULL_UPDATE, dummy));
            gateway.Send(Msg(MessageType.GATEWAY_CLIENT_FULL_UPDATE, second));
            other.WaitFor(m => m.MsgType == MessageType.RADIO_UPDATE && m.Client?.ClientGuid == dummy.ClientGuid,
                "dummy announced");

            other.Send(Msg(MessageType.GATEWAY_CLIENT_METADATA_UPDATE, Forged(dummy)));
            other.Send(Msg(MessageType.GATEWAY_CLIENT_DISCONNECT, Forged(dummy)));
            Flush(other, otherSelf);
            AssertUntouched(dummy, "another gateway");

            dummy.Name = "Renamed";
            gateway.Send(Msg(MessageType.GATEWAY_CLIENT_METADATA_UPDATE, dummy));
            Flush(gateway, self);
            AssertUntouched(dummy, "its own gateway's update");

            gateway.Send(Msg(MessageType.GATEWAY_CLIENT_DISCONNECT, dummy));
            Flush(gateway, self);
            Assert.IsFalse(TestServer.Clients.ContainsKey(dummy.ClientGuid));
            Assert.IsTrue(TestServer.Clients.ContainsKey(second.ClientGuid));
        }

        TestServer.WaitFor(() => !TestServer.Clients.ContainsKey(second.ClientGuid),
            "a gateway's clients to leave with it");
    }

    [TestMethod]
    public void GatewayFullUpdateChangesAnExistingClient() // was known bug #31
    {
        using var watcher = new RawSRSConnection();
        watcher.Join("Watcher4");
        using var gateway = new RawSRSConnection();
        var self = gateway.Join("Gateway");
        var dummy = RawSRSConnection.NewClient("Dummy");
        gateway.Send(Msg(MessageType.GATEWAY_CLIENT_FULL_UPDATE, dummy));

        dummy.RadioInfo.radios[1].freq = 260e6; // the player retunes, changes side, seat and name
        dummy.Name = "Retuned";
        dummy.Coalition = 1;
        dummy.Seat = 1;
        gateway.Send(Msg(MessageType.GATEWAY_CLIENT_FULL_UPDATE, dummy));

        watcher.WaitFor(m => m.MsgType == MessageType.RADIO_UPDATE && m.Client?.ClientGuid == dummy.ClientGuid
                                                                   && m.Client.RadioInfo.radios[1].freq == 260e6
                                                                   && m.Client.Name == "Retuned",
            "the retune to reach other clients");
        AssertUntouched(dummy, "its own update");
        Assert.AreEqual(1, TestServer.Clients[dummy.ClientGuid].Seat);
        Assert.AreEqual(260e6, TestServer.Clients[dummy.ClientGuid].RadioInfo.radios[1].freq);

        // an update without radios keeps the ones it had
        dummy.RadioInfo = null;
        gateway.Send(Msg(MessageType.GATEWAY_CLIENT_FULL_UPDATE, dummy));
        Flush(gateway, self);
        Assert.AreEqual(260e6, TestServer.Clients[dummy.ClientGuid].RadioInfo.radios[1].freq);
    }
    [TestMethod]
    public void AGatewayReconnectingBeforeItsOldSessionDiesTakesOverAtOnce()
    {
        using var old = new RawSRSConnection();
        var gateway = old.Join("Gateway");
        var oldDummy = RawSRSConnection.NewClient("OldDummy");
        old.Send(Msg(MessageType.GATEWAY_CLIENT_FULL_UPDATE, oldDummy));
        TestServer.WaitFor(() => TestServer.Clients.ContainsKey(oldDummy.ClientGuid), "old dummy");

        // like the DIS gateway: same GUID, new dummies, each registered once
        using var again = new RawSRSConnection();
        var dummy = RawSRSConnection.NewClient("NewDummy");
        again.Send(Msg(MessageType.SYNC, gateway));
        again.Send(Msg(MessageType.GATEWAY_CLIENT_FULL_UPDATE, dummy));

        TestServer.WaitFor(() => TestServer.Clients.ContainsKey(dummy.ClientGuid), "new dummy");
        TestServer.WaitFor(() => old.Closed, "the old session to be closed");
        Assert.IsTrue(TestServer.Clients.ContainsKey(gateway.ClientGuid), "the new session's client stays");
        Assert.IsFalse(TestServer.Clients.ContainsKey(oldDummy.ClientGuid));
    }

    [TestMethod]
    public void AClientReconnectingFromAnotherIpTakesOverOnceItsOldSessionHasGone()
    {
        var old = new RawSRSConnection();
        var client = old.Join("Reconnector");

        using var again = new RawSRSConnection("127.0.0.2");
        again.Send(Msg(MessageType.SYNC, client));
        var reply = again.WaitFor(m => m.MsgType == MessageType.SYNC, "SYNC reply while the old session lives");
        Assert.IsNotNull(reply.ServerSettings);
        Assert.IsFalse(old.Closed, "another IP must not end the session");

        old.Dispose();
        TestServer.WaitFor(() => !TestServer.Clients.ContainsKey(client.ClientGuid), "old session to go");

        // the client's next periodic update carries no radios
        again.Send(Msg(MessageType.UPDATE, new ClientData
        {
            ClientGuid = client.ClientGuid, Name = client.Name, Coalition = client.Coalition, RadioInfo = null,
            LatLngPosition = new LatLngPosition(),
        }));
        TestServer.WaitFor(() => TestServer.Clients.ContainsKey(client.ClientGuid), "rejoin");
        Assert.AreEqual(251e6, TestServer.Clients[client.ClientGuid].RadioInfo.radios[1].freq);
    }

    [TestMethod]
    public void AnOldVersionCannotQueueForATakenGuid()
    {
        using var victimConn = new RawSRSConnection();
        var victim = victimConn.Join("Victim");

        using var c = new RawSRSConnection();
        c.Send(new NetworkMessage { MsgType = MessageType.SYNC, Client = Forged(victim), Version = "1.8.0.0" });
        c.WaitFor(m => m.MsgType == MessageType.VERSION_MISMATCH, "VERSION_MISMATCH");
        AssertUntouched(victim, "an old version");
    }

    [TestMethod]
    public void MultiByteCharacterSplitAcrossTcpReadsArrivesIntact() // was known bug #23
    {
        using var c = new RawSRSConnection();
        var client = RawSRSConnection.NewClient("Pilöt 飞行员");
        var json = System.Text.Json.JsonSerializer.Serialize(
            new NetworkMessage { MsgType = MessageType.SYNC, Client = client, Version = "2.4.1.0" },
            new System.Text.Json.JsonSerializerOptions
                { IncludeFields = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var bytes = Encoding.UTF8.GetBytes(json + "\n");

        // split inside the 3-byte UTF-8 sequence for 飞
        var split = Array.IndexOf(bytes, (byte)0xE9) + 1;
        Assert.IsTrue(split > 0, "test setup: name must be sent as raw UTF-8");
        c.SendBytes(bytes[..split]);
        System.Threading.Thread.Sleep(200);
        c.SendBytes(bytes[split..]);

        TestServer.WaitFor(() => TestServer.Clients.ContainsKey(client.ClientGuid), "join");
        Assert.AreEqual(client.Name, TestServer.Clients[client.ClientGuid].Name);
    }

    [TestMethod]
    public void MessagesSplitAndJoinedAnywhereAllArrive()
    {
        using var c = new RawSRSConnection();
        var client = c.Join("Fragmented");
        var bytes = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(1, 5).Select(i =>
        {
            client.Name = $"Name {i}";
            client.Seat = i;
            return System.Text.Json.JsonSerializer.Serialize(Msg(MessageType.UPDATE, client),
                new System.Text.Json.JsonSerializerOptions { IncludeFields = true }) + "\r\n\n";
        })));

        for (var i = 0; i < bytes.Length; i += 97)
        {
            c.SendBytes(bytes[i..Math.Min(i + 97, bytes.Length)]);
            if (i % 5 == 0) System.Threading.Thread.Sleep(1);
        }

        TestServer.WaitFor(() => TestServer.Clients[client.ClientGuid].Name == "Name 5", "the last update");
    }

    [TestMethod]
    public void AConnectionThatNeverEndsItsMessageIsDropped() // was known bug #24
    {
        using var c = new RawSRSConnection();
        var chunk = new byte[64 * 1024];
        Array.Fill(chunk, (byte)'x');
        try
        {
            for (var sent = 0; sent < 4 * 1024 * 1024 && !c.Closed; sent += chunk.Length) c.SendBytes(chunk);
        }
        catch (System.IO.IOException)
        {
            // dropped while we were still sending
        }

        TestServer.WaitFor(() => c.Closed, "the server to drop the connection");
    }

    [TestMethod]
    public void ACompleteMessageCanBeTooLongAsWell() // issue 1051
    {
        using var c = new RawSRSConnection();
        c.SendRaw("{\"Junk\":\"" + new string('x', ClientLimits.MessageBytes) + "\"}\n");
        TestServer.WaitFor(() => c.Closed, "the server to drop the connection");
    }

    [TestMethod]
    public void AClientThatNeverReadsIsDropped() // issue 1051
    {
        using var silent = new RawSRSConnection(read: false);
        var client = RawSRSConnection.NewClient("Silent");
        var sync = System.Text.Encoding.UTF8.GetBytes(
            new NetworkMessage { MsgType = MessageType.SYNC, Client = client }.Encode());
        silent.SendBytes(sync);
        TestServer.WaitFor(() => TestServer.Clients.ContainsKey(client.ClientGuid), "it to join");

        // everybody is told about each change, so this is far more than may wait
        var updates = new[] { 251e6, 252e6 }.Select(frequency =>
        {
            client.RadioInfo.radios[1].freq = frequency;
            return System.Text.Encoding.UTF8.GetBytes(new NetworkMessage { MsgType = MessageType.RADIO_UPDATE, Client = client }.Encode());
        }).ToArray();
        try
        {
            for (var i = 0; i < 80_000 && TestServer.Clients.ContainsKey(client.ClientGuid); i++) silent.SendBytes(updates[i % 2]);
        }
        catch (System.IO.IOException)
        {
            // dropped while we were still sending
        }

        TestServer.WaitFor(() => !TestServer.Clients.ContainsKey(client.ClientGuid), "the server to drop it");
    }

    [TestMethod]
    public void NothingSentAfterARejectedMessageCounts()
    {
        using var c = new RawSRSConnection();
        var client = RawSRSConnection.NewClient("Ghost");
        var options = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
        // both in one read: the first gets the connection closed, the second would have joined a dead session
        c.SendRaw(System.Text.Json.JsonSerializer.Serialize(new NetworkMessage
                      { MsgType = MessageType.SYNC, Client = client, Version = "1.8.0.0" }, options) + "\n" +
                  System.Text.Json.JsonSerializer.Serialize(new NetworkMessage
                      { MsgType = MessageType.SYNC, Client = client, Version = "2.4.1.0" }, options) + "\n");

        TestServer.WaitFor(() => c.Closed, "the connection to close");
        System.Threading.Thread.Sleep(200);
        Assert.IsFalse(TestServer.Clients.ContainsKey(client.ClientGuid));
    }

    [TestMethod]
    public void GarbageLinesAreIgnoredAndTheConnectionKeepsWorking()
    {
        using var c = new RawSRSConnection();
        c.SendRaw("this is not json\n{\"MsgType\":\n\n{}\n");
        var client = c.Join("AfterGarbage");
        Assert.IsTrue(TestServer.Clients.ContainsKey(client.ClientGuid));
    }

    [TestMethod]
    public void DisconnectingRemovesTheClientAndTellsEveryone()
    {
        using var watcher = new RawSRSConnection();
        watcher.Join("Watcher3");

        var leaver = new RawSRSConnection();
        var client = leaver.Join("Leaver");
        leaver.Dispose();

        watcher.WaitFor(m => m.MsgType == MessageType.CLIENT_DISCONNECT && m.Client?.ClientGuid == client.ClientGuid,
            "CLIENT_DISCONNECT");
        Assert.IsFalse(TestServer.Clients.ContainsKey(client.ClientGuid));
    }
}
