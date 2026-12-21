using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Ciribob.DCS.SimpleRadio.Standalone.Common.Models.NetworkMessage;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Server;

/// <summary>
///     Voice is only accepted from the IP a client's TCP connection uses, because GUIDs are public (was known bug
///     #32). TCP connections here come from 127.0.0.1; 127.0.0.2 plays the attacker's machine.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public class ServerVoiceAddressTests
{
    private const string Home = "127.0.0.1";
    private const string Elsewhere = "127.0.0.2";

    [ClassInitialize]
    public static void Start(TestContext _)
    {
        TestServer.EnsureStarted();
    }

    private static UdpClient Udp(string from)
    {
        var udp = new UdpClient(new IPEndPoint(IPAddress.Parse(from), 0));
        udp.Connect(TestServer.Endpoint);
        return udp;
    }

    private static void Ping(UdpClient udp, string guid)
    {
        udp.Send(Encoding.ASCII.GetBytes(guid), 22);
    }

    private static void Speak(UdpClient udp, string guid)
    {
        var bytes = new UDPVoicePacket
        {
            AudioPart1Bytes = new byte[] { 1, 2, 3, 4 }, AudioPart1Length = 4,
            Frequencies = new[] { 251e6 }, Modulations = new[] { (byte)Modulation.AM }, Encryptions = new byte[] { 0 },
            UnitId = 1, PacketNumber = 1, GuidBytes = Encoding.ASCII.GetBytes(guid),
            OriginalClientGuidBytes = Encoding.ASCII.GetBytes(guid),
        }.EncodePacket();
        udp.Send(bytes, bytes.Length);
    }

    /// <summary>The next datagram, or null if none comes in time.</summary>
    private static byte[] Receive(UdpClient udp, int ms)
    {
        udp.Client.ReceiveTimeout = ms;
        try
        {
            IPEndPoint from = null;
            return udp.Receive(ref from);
        }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.TimedOut)
        {
            return null;
        }
    }

    private static string SpeakerIn(byte[] packet)
    {
        return packet == null ? null : UDPVoicePacket.DecodeVoicePacket(packet)?.Guid;
    }

    private static UdpClient ConnectVoice(SRClientBase client)
    {
        var udp = Udp(Home);
        Ping(udp, client.ClientGuid);
        Assert.AreEqual(22, Receive(udp, 3000)?.Length, $"{client.Name}'s ping reply");
        return udp;
    }

    [TestMethod]
    public void AnotherAddressCannotRedirectAPlayersVoice()
    {
        using var victimConn = new RawSrsConnection();
        using var talkerConn = new RawSrsConnection();
        var victim = victimConn.Join("Victim");
        var talker = talkerConn.Join("Talker");
        using var victimVoice = ConnectVoice(victim);
        using var talkerVoice = ConnectVoice(talker);

        using var attacker = Udp(Elsewhere);
        Ping(attacker, victim.ClientGuid);
        Speak(attacker, victim.ClientGuid);
        Assert.IsNull(Receive(attacker, 500), "attacker got a reply");
        Assert.AreEqual(victimVoice.Client.LocalEndPoint, TestServer.Clients[victim.ClientGuid].VoipPort);

        Speak(talkerVoice, talker.ClientGuid);
        Assert.AreEqual(talker.ClientGuid, SpeakerIn(Receive(victimVoice, 3000)), "victim still hears");
        Assert.IsNull(Receive(attacker, 300), "attacker hears nothing");
    }

    [TestMethod]
    public void AnotherAddressCannotTransmitAsAPlayer()
    {
        using var victimConn = new RawSrsConnection();
        using var listenerConn = new RawSrsConnection();
        var victim = victimConn.Join("Victim");
        using var listener = ConnectVoice(listenerConn.Join("Listener"));

        using var attacker = Udp(Elsewhere);
        Speak(attacker, victim.ClientGuid);
        Assert.IsNull(Receive(listener, 500), "forged voice forwarded");

        using var victimVoice = Udp(Home);
        Speak(victimVoice, victim.ClientGuid);
        Assert.AreEqual(victim.ClientGuid, SpeakerIn(Receive(listener, 3000)), "the player's own voice");
    }

    [TestMethod]
    public void APingThatArrivesBeforeTheTcpSyncStillCounts() // was known bug #16
    {
        var listener = RawSrsConnection.NewClient("EarlyBird");
        using var early = Udp(Home);
        using var attacker = Udp(Elsewhere);
        Ping(early, listener.ClientGuid);
        Ping(attacker, listener.ClientGuid);
        Assert.AreEqual(22, Receive(early, 3000)?.Length, "ping reply");
        Assert.AreEqual(22, Receive(attacker, 3000)?.Length, "ping reply");

        using var listenerConn = new RawSrsConnection();
        listenerConn.Send(new NetworkMessage
            { MsgType = NetworkMessage.MessageType.SYNC, Client = listener, Version = "2.4.1.0" });
        listenerConn.WaitFor(m => m.MsgType == NetworkMessage.MessageType.SYNC, "SYNC reply");

        using var speakerConn = new RawSrsConnection();
        var speaker = speakerConn.Join("Speaker");
        using var voice = ConnectVoice(speaker);
        Speak(voice, speaker.ClientGuid);

        Assert.AreEqual(speaker.ClientGuid, SpeakerIn(Receive(early, 3000)), "heard without another ping");
        Assert.IsNull(Receive(attacker, 300), "an early ping from another IP doesn't count");
    }

    [TestMethod]
    public void TheCheckCanBeTurnedOffInServerCfg()
    {
        using var conn = new RawSrsConnection();
        using var listenerConn = new RawSrsConnection();
        var client = conn.Join("SplitTunnel");
        using var listener = ConnectVoice(listenerConn.Join("Listener"));
        using var voice = Udp(Elsewhere);

        TestServer.Settings.SetServerSetting(ServerSettingsKeys.ALLOW_VOICE_FROM_OTHER_IPS, true);
        try
        {
            Ping(voice, client.ClientGuid);
            Assert.AreEqual(22, Receive(voice, 3000)?.Length, "ping reply");
            Speak(voice, client.ClientGuid);
            Assert.AreEqual(client.ClientGuid, SpeakerIn(Receive(listener, 3000)));
        }
        finally
        {
            TestServer.Settings.SetServerSetting(ServerSettingsKeys.ALLOW_VOICE_FROM_OTHER_IPS, false);
        }
    }

    [TestMethod]
    public void AGatewaySpeaksForItsClientsFromItsOwnAddressOnly()
    {
        using var listenerConn = new RawSrsConnection();
        using var listener = ConnectVoice(listenerConn.Join("Listener"));

        // as the DIS and DCS gateways do: one TCP connection and one UDP socket for every client they create
        using var gatewayConn = new RawSrsConnection();
        var gateway = RawSrsConnection.NewClient("Gateway");
        gateway.Gateway = true;
        gatewayConn.Send(new NetworkMessage { MsgType = MessageType.SYNC, Client = gateway, Version = "2.4.1.0" });
        using var gatewayVoice = Udp(Home);
        foreach (var name in new[] { "Dummy 1", "Dummy 2" })
        {
            var dummy = RawSrsConnection.NewClient(name);
            dummy.GatewayClient = true;
            gatewayConn.Send(new NetworkMessage
                { MsgType = MessageType.GATEWAY_CLIENT_FULL_UPDATE, Client = dummy, Version = "2.4.1.0" });
            TestServer.WaitFor(() => TestServer.Clients.ContainsKey(dummy.ClientGuid), name + " to register");

            Speak(gatewayVoice, dummy.ClientGuid);
            Assert.AreEqual(dummy.ClientGuid, SpeakerIn(Receive(listener, 3000)), name);

            using var attacker = Udp(Elsewhere);
            Speak(attacker, dummy.ClientGuid);
            Assert.IsNull(Receive(listener, 300), "forged as " + name);
        }
    }
}
