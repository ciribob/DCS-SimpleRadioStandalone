using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>The voice connection of a client, with a server played by the test.</summary>
[TestClass]
public class VoiceConnectionTests
{
    private readonly UDPVoiceHandler _voice;
    private UdpClient _server = new(new IPEndPoint(IPAddress.Loopback, 0)) { Client = { ReceiveTimeout = 5000 } };

    public VoiceConnectionTests()
    {
        _voice = new UDPVoiceHandler(ShortGuid.NewGuid(), (IPEndPoint)_server.Client.LocalEndPoint);
    }

    [TestCleanup]
    public void Stop()
    {
        _voice.RequestStop();
        _server.Dispose();
    }

    [TestMethod]
    public void PacketsThatHadToWaitGoOutInOrder()
    {
        _voice.Connect();
        var client = ReceivePing();
        for (ulong number = 1; number <= 20; number++) Send(number);

        Answer(client);
        CollectionAssert.AreEqual(Enumerable.Range(1, 20).ToArray(),
            Enumerable.Range(0, 20).Select(_ => (int)ReceiveVoice()).ToArray());
    }

    [TestMethod]
    public void NoPacketWaitsForTheNextAfterAnError()
    {
        _voice.Connect();
        Answer(ReceivePing());
        TestServer.WaitFor(() => _voice.Ready, "voice");

        // the server is away for a moment: Windows reports that as errors on our side
        var at = (IPEndPoint)_server.Client.LocalEndPoint;
        _server.Dispose();
        for (ulong lost = 1; lost <= 5; lost++)
        {
            Send(lost);
            Thread.Sleep(20);
        }

        _server = new UdpClient(at) { Client = { ReceiveTimeout = 5000 } };
        Thread.Sleep(300);
        while (_server.Available > 0)
        {
            var from = new IPEndPoint(IPAddress.Any, 0);
            if (_server.Receive(ref from).Length == 22) Answer(from);
        }

        for (ulong number = 100; number < 110; number++)
        {
            Send(number);
            Assert.AreEqual(number, ReceiveVoice());
        }
    }

    [TestMethod]
    public void VoiceArrivesOnceTheServerAnswered()
    {
        var ready = new List<bool>();
        _voice.ReadyChanged += ready.Add;
        _voice.Connect();
        var client = ReceivePing();
        var voice = Packet(7);
        voice.GuidBytes = voice.OriginalClientGuidBytes = new byte[22];
        var packet = voice.EncodePacket();
        Answer(client);
        _server.Send(packet, packet.Length, client);

        Assert.IsTrue(_voice.EncodedAudio.TryTake(out var received, 5000));
        CollectionAssert.AreEqual(packet, received);
        _voice.RequestStop();
        TestServer.WaitFor(() => !_voice.Ready, "it to stop");
        CollectionAssert.AreEqual(new[] { true, false }, ready);
        Assert.IsFalse(_voice.EncodedAudio.TryTake(out _));
    }

    private IPEndPoint ReceivePing()
    {
        var from = new IPEndPoint(IPAddress.Any, 0);
        Assert.HasCount(22, _server.Receive(ref from));
        return from;
    }

    private void Answer(IPEndPoint client)
    {
        _server.Send(new byte[22], 22, client);
    }

    private ulong ReceiveVoice()
    {
        while (true)
        {
            var from = new IPEndPoint(IPAddress.Any, 0);
            var bytes = _server.Receive(ref from);
            if (bytes.Length > 22) return UDPVoicePacket.DecodeVoicePacket(bytes).PacketNumber;
            Answer(from);
        }
    }

    private void Send(ulong number)
    {
        _voice.Send(Packet(number));
    }

    private static UDPVoicePacket Packet(ulong number)
    {
        return new UDPVoicePacket
        {
            AudioPart1Bytes = [1, 2, 3], AudioPart1Length = 3, Frequencies = [251e6], Modulations = [(byte)Modulation.AM],
            Encryptions = [0], UnitId = 1, PacketNumber = number
        };
    }
}
