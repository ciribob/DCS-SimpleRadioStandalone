using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Ciribob.DCS.SimpleRadio.Standalone.Gateway;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.Gateway;

/// <summary>What the DCS gateway sends to SRS for what DCS tells it.</summary>
[TestClass]
public class GatewayTests
{
    private const uint Huey = 16777474;
    private const uint Hornet = 16777475;
    private readonly RecordingServer _server = new();
    private SRSGateway _gateway;
    private int _sample;

    [TestInitialize]
    public void Start()
    {
        _gateway = Connect(_server.Endpoint.Port);
        WaitFor(() => Received(NetworkMessage.MessageType.SYNC).Count == 1, "the gateway");
    }

    [TestCleanup]
    public void Stop()
    {
        _gateway.Stop();
        _server.Dispose();
    }

    [TestMethod]
    public void PlayersAreRelayedAsInTheRecording()
    {
        Aircraft(5, "UH-1H");
        Player(7, "Viper", 2, 1, Huey, 0, 5);
        _gateway.OnRadioState(Huey, 0, true, 251.0009e6, 0);
        _gateway.OnRadioState(Huey, 1, true, 30.0004e6, 1);
        _gateway.OnRadioState(Huey, 2, false, 124e6, 0);
        WaitFor(() => Dummies().Any(d => d.RadioInfo.radios[2].freq > 1e6), "the player");
        Player(8, "Öko", 1, 0, Hornet, 1, 6); // on the intercom
        WaitFor(() => Dummies().Any(d => d.Name.EndsWith("Öko")), "the second player");
        Thread.Sleep(1200); // others need to know them first

        Speak(7, 10); // not on the radio
        _gateway.OnTransmitStart(Huey, 0, 0b11);
        Speak(8, 10);
        Speak(7, 34);
        _gateway.OnTransmitFinish(Huey);
        Speak(7, 10); // DCS says it ended before its last sound comes
        Thread.Sleep(1400);
        Speak(7, 10);

        _gateway.OnTransmitStart(Huey, 3, 0b10);
        Speak(7, 20);
        _gateway.OnTransmitFinish(Huey);
        Thread.Sleep(300);

        _gateway.OnRadioState(Huey, 0, true, 118.00833e6, 0);
        WaitFor(() => Dummies().Any(d => d.RadioInfo.radios[1].freq is > 1e6 and < 200e6), "the new frequency");
        _gateway.OnPeerClosed(8);
        Player(7, "Viper", 0, 1, 0, 0, 0);
        WaitFor(() => Received(NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT).Count == 2, "both to leave");

        Golden.AssertText("gateway.txt", Recording());
    }

    [TestMethod]
    public void ARealClientTakesTheSeat()
    {
        _server.Others.Add(new SRClientBase
        {
            ClientGuid = ShortGuid.NewGuid(), Name = "Viper", Seat = 0, Coalition = 2,
            RadioInfo = new PlayerRadioInfoBase { unitId = Huey }, LatLngPosition = new LatLngPosition()
        });
        _gateway.Stop();
        _gateway = Connect(_server.Endpoint.Port);
        Player(7, "Viper", 2, 1, Huey, 0, 5);
        Player(8, "Gunner", 2, 1, Huey, 1, 5);
        _gateway.OnRadioState(Huey, 0, true, 251e6, 0);
        WaitFor(() => Dummies().Any(d => d.Name.EndsWith("Gunner")), "the gunner");
        Thread.Sleep(2500);

        // Viper can be there for a moment, before the gateway knows who is on the server
        var viper = _server.Messages.LastOrDefault(message => message.Client?.Name == "[DCS] Viper");
        Assert.IsTrue(viper is null or { MsgType: NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT });

        _gateway.OnTransmitStart(Huey, 0, 1);
        Speak(7, 20);
        Speak(8, 20);
        WaitFor(() => _server.Voice.Count >= 4, "the voice of the gunner");
        var gunner = Dummies().Last(d => d.Name.EndsWith("Gunner")).ClientGuid;
        Assert.IsTrue(_server.Voice.All(voice => voice.Packet.Guid == gunner));
    }

    [TestMethod]
    public void EveryoneIsBackAfterTheServerWas()
    {
        Player(7, "Viper", 2, 1, Huey, 0, 5);
        _gateway.OnRadioState(Huey, 0, true, 251e6, 0);
        WaitFor(() => Dummies().Any(d => d.RadioInfo.radios[1].freq > 1e6), "the player");
        var before = Dummies().Count;

        var clock = Stopwatch.StartNew();
        _server.DropEveryone();
        WaitFor(() => Dummies().Count > before, "the player again", 15000);
        Assert.IsGreaterThan(1900, clock.ElapsedMilliseconds, "it waits 2 seconds first");
        Assert.AreEqual(Dummies()[0].ClientGuid, Dummies()[^1].ClientGuid);
        Assert.AreEqual(251e6, Dummies()[^1].RadioInfo.radios[1].freq);

        Thread.Sleep(1200);
        _gateway.OnTransmitStart(Huey, 0, 1);
        Speak(7, 20);
        WaitFor(() => _server.Voice.Count >= 4, "their voice");
    }

    [TestMethod]
    public void StoppingLeavesTheServer()
    {
        WaitFor(() => _server.Connections == 1, "the connection");
        _gateway.Stop();
        WaitFor(() => _server.Connections == 0, "the end of the connection", 1000);
    }

    private static SRSGateway Connect(int port)
    {
        var gateway = new SRSGateway(new GatewayConfig { SRSPort = port });
        gateway.Start();
        return gateway;
    }

    private void Aircraft(int slot, string type)
    {
        Message(4, 1,
            new { roomData = new { roomName = "[Intercom]:" + type, roomKey = new { roomType = 1, unitID = slot } } });
    }

    private void Player(int peer, string name, int side, int mode, uint aircraft, int seat, int slot)
    {
        Message(14, peer,
            new { unitID = slot, senderData = new { senderKey = new { senderID = aircraft, crewID = seat } } });
        Message(8, peer, new { peerName = name, peerSide = side, vcMode = mode });
    }

    private void Message(int type, int peer, object data)
    {
        _gateway.OnVoiceChatMessage(JsonSerializer.Serialize(new
            { messageType = type, content = new { header = new { fromPeerID = peer }, data } }));
    }

    /// <summary>In steps of 10 ms, like DCS.</summary>
    private void Speak(int peer, int steps)
    {
        var sound = new short[480];
        for (var step = 0; step < steps; step++)
        {
            for (var i = 0; i < sound.Length; i++, _sample++)
                sound[i] = (short)(8000 * Math.Sin(_sample * 0.05 + 3 * Math.Sin(_sample * 0.0007)));
            // give the worker time to see that a transmission started: sound for nobody isn't even queued
            Thread.Sleep(step == 0 ? 60 : 2);
            _gateway.OnPeerAudio(peer, sound, 48000);
        }
    }

    private List<NetworkMessage> Received(NetworkMessage.MessageType type)
    {
        return _server.Messages.Where(message => message.MsgType == type).ToList();
    }

    private List<SRClientBase> Dummies()
    {
        return Received(NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE).Select(message => message.Client)
            .ToList();
    }

    private string Recording()
    {
        var names = new Dictionary<string, string>();
        var text = new StringBuilder();
        string last = null;
        foreach (var message in _server.Messages)
        {
            var client = message.Client;
            if (client == null) continue;
            names[client.ClientGuid] = client.Name;
            var line = $"{message.MsgType} '{client.Name}' side {client.Coalition} seat {client.Seat} " +
                       $"gateway {client.Gateway}/{client.GatewayClient} record {client.AllowRecord}";
            if (client.RadioInfo is { } info)
                line += $" unit {info.unitId} '{info.unit}' " + string.Join(" ", info.radios.Select((r, i) => (r, i))
                    .Where(x => x.r.modulation != Modulation.DISABLED)
                    .Select(x => $"{x.i}:{x.r.freq}{x.r.modulation}"));
            // how many updates it takes until everything is known depends on the clock
            if (message.MsgType == NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE && line == last) continue;
            text.AppendLine(last = line);
        }

        foreach (var (packet, _) in _server.Voice)
            text.AppendLine($"{names[packet.Guid]}{(packet.Guid == packet.OriginalClientGuid ? "" : " relayed")} " +
                            $"{packet.PacketNumber} on {string.Join(",", packet.Frequencies)} " +
                            $"{string.Join(",", packet.Modulations)} key {string.Join(",", packet.Encryptions)} " +
                            $"unit {packet.UnitId} hops {packet.RetransmissionCount} " +
                            Convert.ToHexString(SHA256.HashData(packet.AudioPart1Bytes))[..8]);
        return text.ToString();
    }

    private static void WaitFor(Func<bool> condition, string what, int ms = 10000)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.ElapsedMilliseconds > ms) Assert.Fail($"Timed out waiting for {what}");
            Thread.Sleep(10);
        }
    }
}