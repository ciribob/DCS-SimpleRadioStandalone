using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Server;

/// <summary>
///     In-process integration tests: a real server on a loopback port, and real TCP/UDP client handlers.
///     They pin who the server forwards a voice packet to.
///     Note: the server and client still use process-wide singletons (settings, connected clients, event bus),
///     so all clients here share one client list, and only one server can run per test process. Removing
///     that is phase 3 and 4 of the modernisation plan.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public class ServerRoutingTests
{
    private static readonly List<(TCPClientHandler tcp, UDPVoiceHandler udp)> Clients = new();
    private static IPEndPoint _endpoint;

    [ClassInitialize]
    public static void StartServer(TestContext _)
    {
        TestServer.EnsureStarted();
        _endpoint = TestServer.Endpoint;
    }

    [ClassCleanup]
    public static void DisconnectClients()
    {
        foreach (var (tcp, udp) in Clients)
        {
            udp.RequestStop();
            tcp.RequestDisconnectAsync().Wait(2000);
        }
    }

    private static (string guid, UDPVoiceHandler udp) Join(string name, int coalition, double freq,
        Modulation mod, uint unitId)
    {
        var guid = ShortGuid.NewGuid();
        var radio = new PlayerRadioInfoBase { unitId = unitId, unit = "Test" };
        radio.radios[1] = new RadioBase { freq = freq, modulation = mod };
        var self = new SRClientBase
        {
            ClientGuid = guid, Name = name, Coalition = coalition, RadioInfo = radio,
            LatLngPosition = new LatLngPosition(),
        };

        var tcp = new TCPClientHandler(guid, self);
        tcp.TryConnect(_endpoint);
        // start UDP only once the server knows the client from the TCP sync: pinging earlier loses the
        // voice endpoint until the next ping, 15 s later (known-bugs.md #16)
        WaitFor(() => ServerClients().TryGetValue(guid, out var s) && s.RadioInfo?.radios[1]?.freq == freq,
            $"the server to see {name}");

        var udp = new UDPVoiceHandler(guid, _endpoint);
        udp.Connect();
        Clients.Add((tcp, udp));

        WaitFor(() => udp.Ready && ServerClients()[guid].VoipPort != null, $"{name}'s voice to connect");
        return (guid, udp);
    }

    private static System.Collections.Concurrent.ConcurrentDictionary<string, SRClientBase> ServerClients() => TestServer.Clients;
    private static void WaitFor(Func<bool> condition, string what, int ms = 10000) => TestServer.WaitFor(condition, what, ms);

    private static void Drain(UDPVoiceHandler udp)
    {
        while (udp.EncodedAudio.TryTake(out _))
        {
        }
    }

    private static int VoicePacketsFrom(UDPVoiceHandler udp, string senderGuid, int waitMs)
    {
        var count = 0;
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < waitMs)
            if (udp.EncodedAudio.TryTake(out var bytes, 20))
            {
                var p = UDPVoicePacket.DecodeVoicePacket(bytes);
                if (p != null && p.Guid == senderGuid) count++;
            }

        return count;
    }

    private static void Transmit(string guid, UDPVoiceHandler udp, double freq, Modulation mod, uint unitId,
        int packets)
    {
        for (var i = 0; i < packets; i++)
        {
            udp.Send(new UDPVoicePacket
            {
                AudioPart1Bytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 },
                AudioPart1Length = 8,
                Frequencies = new[] { freq },
                Modulations = new[] { (byte)mod },
                Encryptions = new byte[] { 0 },
                UnitId = unitId,
                PacketNumber = (ulong)(i + 1),
                GuidBytes = Encoding.ASCII.GetBytes(guid),
                OriginalClientGuidBytes = Encoding.ASCII.GetBytes(guid),
            });
            Thread.Sleep(40);
        }
    }

    [TestMethod]
    public void VoiceIsForwardedOnlyToClientsTunedToTheFrequency()
    {
        var (sender, senderUdp) = Join("Sender", 2, 251e6, Modulation.AM, 101);
        var (_, tunedUdp) = Join("Tuned", 2, 251e6, Modulation.AM, 102);
        var (_, otherFreqUdp) = Join("OtherFreq", 2, 30e6, Modulation.FM, 103);
        var (_, otherSideUdp) = Join("Red", 1, 251e6, Modulation.AM, 104);
        Drain(senderUdp);
        Drain(tunedUdp);
        Drain(otherFreqUdp);
        Drain(otherSideUdp);

        Transmit(sender, senderUdp, 251e6, Modulation.AM, 101, 10);

        Assert.AreEqual(10, VoicePacketsFrom(tunedUdp, sender, 1500), "tuned client");
        Assert.AreEqual(0, VoicePacketsFrom(otherFreqUdp, sender, 300), "client on another frequency");
        Assert.AreEqual(0, VoicePacketsFrom(senderUdp, sender, 300), "the sender itself");
        // with COALITION_AUDIO_SECURITY off, the other coalition hears it too
        Assert.AreEqual(10, VoicePacketsFrom(otherSideUdp, sender, 300), "other coalition, security off");
    }
}
