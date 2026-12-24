using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NLog;
using NLog.Config;
using NLog.Targets;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Server.Core;
using SRS.Tests.Support;

namespace SRS.Server.Tests;

/// <summary>
///     In-process integration tests: a real server on a loopback port, and real TCP/UDP client handlers.
///     They pin who the server forwards a voice packet to.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory("Integration")]
public class ServerRoutingTests
{
    private static readonly List<(ServerConnection tcp, VoiceConnection udp)> Clients = new();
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

    private static (string guid, VoiceConnection udp) Join(string name, int coalition, double freq,
        Modulation mod, uint unitId)
    {
        var guid = ShortGuid.NewGuid();
        var radio = new PlayerRadioData { unitId = unitId, unit = "Test" };
        radio.radios[1] = new RadioData { freq = freq, modulation = mod };
        var self = new ClientData
        {
            ClientGuid = guid, Name = name, Coalition = coalition, RadioInfo = radio,
            LatLngPosition = new LatLngPosition(),
        };

        var tcp = new ServerConnection(self, new ConnectedClients(), new SyncedServerSettings());
        tcp.TryConnect(_endpoint);
        // start UDP only once the server knows the client from the TCP sync: pinging earlier loses the
        // voice endpoint until the next ping, 15 s later (known-bugs.md #16)
        WaitFor(() => ServerClients().TryGetValue(guid, out var s) && s.RadioInfo?.radios[1]?.freq == freq,
            $"the server to see {name}");

        var udp = new VoiceConnection(guid, _endpoint);
        udp.Connect();
        Clients.Add((tcp, udp));

        WaitFor(() => udp.Ready && ServerClients()[guid].VoipPort != null, $"{name}'s voice to connect");
        return (guid, udp);
    }

    private static System.Collections.Concurrent.ConcurrentDictionary<string, ServerClient> ServerClients() => TestServer.Clients;
    private static void WaitFor(Func<bool> condition, string what, int ms = 10000) => TestServer.WaitFor(condition, what, ms);

    private static void Drain(VoiceConnection udp)
    {
        while (udp.EncodedAudio.TryTake(out _))
        {
        }
    }

    private static int VoicePacketsFrom(VoiceConnection udp, string senderGuid, int waitMs)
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

    private static void Transmit(string guid, VoiceConnection udp, double freq, Modulation mod, uint unitId,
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
    public void AListenerWhoseProgramIsGoneCausesNoErrors() // was known bug #182
    {
        var (sender, senderUDP) = Join("StillTalking", 2, 255e6, Modulation.AM, 141);
        var (_, goneUDP) = Join("Gone", 2, 255e6, Modulation.AM, 142);
        var (_, otherUDP) = Join("StillThere", 2, 255e6, Modulation.AM, 143);
        goneUDP.RequestStop(); // closes its port, while the server still counts it as here
        Thread.Sleep(300);
        Drain(otherUDP);

        var errors = new MemoryTarget { Layout = "${message} ${exception}" };
        var before = LogManager.Configuration;
        var configuration = new LoggingConfiguration();
        configuration.AddRule(LogLevel.Error, LogLevel.Fatal, errors, "*UDPVoiceRouter");
        LogManager.Configuration = configuration;
        try
        {
            Transmit(sender, senderUDP, 255e6, Modulation.AM, 141, 10);
            Assert.AreEqual(10, VoicePacketsFrom(otherUDP, sender, 1000));
            Assert.AreEqual(0, errors.Logs.Count, errors.Logs.FirstOrDefault());
        }
        finally
        {
            LogManager.Configuration = before;
        }
    }

    [TestMethod]
    public void VoiceIsForwardedOnlyToClientsTunedToTheFrequency()
    {
        var (sender, senderUDP) = Join("Sender", 2, 251e6, Modulation.AM, 101);
        var (_, tunedUDP) = Join("Tuned", 2, 251e6, Modulation.AM, 102);
        var (_, otherFreqUDP) = Join("OtherFreq", 2, 30e6, Modulation.FM, 103);
        var (_, otherSideUDP) = Join("Red", 1, 251e6, Modulation.AM, 104);
        Drain(senderUDP);
        Drain(tunedUDP);
        Drain(otherFreqUDP);
        Drain(otherSideUDP);

        Transmit(sender, senderUDP, 251e6, Modulation.AM, 101, 10);

        Assert.AreEqual(10, VoicePacketsFrom(tunedUDP, sender, 1500), "tuned client");
        Assert.AreEqual(0, VoicePacketsFrom(otherFreqUDP, sender, 300), "client on another frequency");
        Assert.AreEqual(0, VoicePacketsFrom(senderUDP, sender, 300), "the sender itself");
        // with COALITION_AUDIO_SECURITY off, the other coalition hears it too
        Assert.AreEqual(10, VoicePacketsFrom(otherSideUDP, sender, 300), "other coalition, security off");
    }
}
