using System;
using System.Linq;
using System.Text;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Ciribob.DCS.SimpleRadio.Standalone.Common.Models.NetworkMessage;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Server;

/// <summary>
///     The server's TCP sync protocol, driven over raw TCP so the tests send exactly what any client could.
///     Tests tagged KnownBug pin today's (wrong) behaviour; see docs/architecture/known-bugs.md.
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
        using var watcher = new RawSrsConnection();
        var watcherClient = watcher.Join("Watcher");

        using var joiner = new RawSrsConnection();
        var client = RawSrsConnection.NewClient("Joiner");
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

    [TestMethod]
    public void UnversionedClientIsDisconnected()
    {
        using var c = new RawSrsConnection();
        var client = RawSrsConnection.NewClient("NoVersion");
        c.Send(new NetworkMessage { MsgType = MessageType.SYNC, Client = client, Version = null });

        TestServer.WaitFor(() => c.Closed, "the server to close the connection");
        Assert.IsFalse(TestServer.Clients.ContainsKey(client.ClientGuid));
    }

    [TestMethod]
    public void OldClientGetsVersionMismatchAndIsDisconnected()
    {
        using var c = new RawSrsConnection();
        var client = RawSrsConnection.NewClient("OldVersion");
        c.Send(new NetworkMessage { MsgType = MessageType.SYNC, Client = client, Version = "1.8.0.0" });

        c.WaitFor(m => m.MsgType == MessageType.VERSION_MISMATCH, "VERSION_MISMATCH");
        TestServer.WaitFor(() => c.Closed, "the server to close the connection");
        Assert.IsFalse(TestServer.Clients.ContainsKey(client.ClientGuid));
    }

    [TestMethod]
    [TestCategory("KnownBug")] // known-bugs.md #20
    public void RejectedClientsMessageIsStillProcessed()
    {
        using var watcher = new RawSrsConnection();
        watcher.Join("Watcher2");

        using var c = new RawSrsConnection();
        var client = RawSrsConnection.NewClient("Rejected");
        c.Send(new NetworkMessage { MsgType = MessageType.SYNC, Client = client, Version = "1.8.0.0" });

        // the version check disconnects the client but then falls through to the SYNC handler, which
        // announces the rejected client to everyone
        Assert.IsTrue(watcher.Saw(m => m.MsgType == MessageType.RADIO_UPDATE
                                       && m.Client?.ClientGuid == client.ClientGuid, 2000),
            "KnownBug #20: rejected client announced");
    }

    [TestMethod]
    public void ExternalAwacsPasswordsSetCoalition()
    {
        TestServer.Settings.SetGeneralSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE, true);
        TestServer.Settings.SetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_BLUE_PASSWORD,
            "blue-pw");
        TestServer.Settings.SetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_RED_PASSWORD,
            "red-pw");
        try
        {
            foreach (var (pw, expected) in new[] { ("blue-pw", 2), ("red-pw", 1), ("wrong", 0), ("", 0) })
            {
                using var c = new RawSrsConnection();
                var client = c.Join("Eam " + pw, 0);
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
            TestServer.Settings.SetGeneralSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE, false);
        }
    }

    [TestMethod]
    [TestCategory("KnownBug")] // known-bugs.md #21
    public void AnyClientCanResetAnotherClientsCoalitionWithEamDisconnect()
    {
        using var victimConn = new RawSrsConnection();
        var victim = victimConn.Join("Victim", 2);

        using var attacker = new RawSrsConnection();
        var attackerClient = attacker.Join("Attacker", 1);

        // the attacker names the victim's GUID (visible to everyone in the SYNC client list)
        attacker.Send(new NetworkMessage
        {
            MsgType = MessageType.EXTERNAL_AWACS_MODE_DISCONNECT,
            Client = new SRClientBase { ClientGuid = victim.ClientGuid, Name = attackerClient.Name },
            Version = "2.4.1.0",
        });

        TestServer.WaitFor(() => TestServer.Clients[victim.ClientGuid].Coalition == 0,
            "KnownBug #21: victim's coalition reset");
        Assert.AreEqual("---", TestServer.Clients[victim.ClientGuid].Name); // "" is stored as "---"
    }

    [TestMethod]
    [TestCategory("KnownBug")] // known-bugs.md #22
    public void AnyConnectionCanRemoveAnotherClientWithGatewayDisconnect()
    {
        using var victimConn = new RawSrsConnection();
        var victim = victimConn.Join("GatewayVictim", 2);

        // no SYNC, no version: gateway messages skip the connected-client check entirely
        using var attacker = new RawSrsConnection();
        attacker.Send(new NetworkMessage
        {
            MsgType = MessageType.GATEWAY_CLIENT_DISCONNECT,
            Client = new SRClientBase { ClientGuid = victim.ClientGuid },
        });

        TestServer.WaitFor(() => !TestServer.Clients.ContainsKey(victim.ClientGuid),
            "KnownBug #22: victim removed from the server's client list");
        victimConn.WaitFor(m => m.MsgType == MessageType.CLIENT_DISCONNECT
                                && m.Client?.ClientGuid == victim.ClientGuid,
            "everyone told the victim left");
    }

    [TestMethod]
    [TestCategory("KnownBug")] // known-bugs.md #22
    public void AnyConnectionCanRenameAnotherClientWithGatewayMetadataUpdate()
    {
        using var victimConn = new RawSrsConnection();
        var victim = victimConn.Join("RenameVictim", 2);

        using var attacker = new RawSrsConnection();
        attacker.Send(new NetworkMessage
        {
            MsgType = MessageType.GATEWAY_CLIENT_METADATA_UPDATE,
            Client = new SRClientBase
            {
                ClientGuid = victim.ClientGuid, Name = "Hijacked", Coalition = 1,
                LatLngPosition = new LatLngPosition(),
            },
        });

        TestServer.WaitFor(() => TestServer.Clients[victim.ClientGuid].Name == "Hijacked",
            "KnownBug #22: victim renamed");
        Assert.AreEqual(1, TestServer.Clients[victim.ClientGuid].Coalition);
    }

    [TestMethod]
    [TestCategory("KnownBug")] // known-bugs.md #23
    public void MultiByteCharacterSplitAcrossTcpReadsIsCorrupted()
    {
        using var c = new RawSrsConnection();
        var client = RawSrsConnection.NewClient("Pilöt 飞行员");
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
        var name = TestServer.Clients[client.ClientGuid].Name;
        Assert.AreNotEqual(client.Name, name, "KnownBug #23: name should be corrupted today");
        StringAssert.Contains(name, "\uFFFD");
    }

    [TestMethod]
    public void GarbageLinesAreIgnoredAndTheConnectionKeepsWorking()
    {
        using var c = new RawSrsConnection();
        c.SendRaw("this is not json\n{\"MsgType\":\n\n{}\n");
        var client = c.Join("AfterGarbage");
        Assert.IsTrue(TestServer.Clients.ContainsKey(client.ClientGuid));
    }

    [TestMethod]
    public void DisconnectingRemovesTheClientAndTellsEveryone()
    {
        using var watcher = new RawSrsConnection();
        watcher.Join("Watcher3");

        var leaver = new RawSrsConnection();
        var client = leaver.Join("Leaver");
        leaver.Dispose();

        watcher.WaitFor(m => m.MsgType == MessageType.CLIENT_DISCONNECT && m.Client?.ClientGuid == client.ClientGuid,
            "CLIENT_DISCONNECT");
        Assert.IsFalse(TestServer.Clients.ContainsKey(client.ClientGuid));
    }
}
