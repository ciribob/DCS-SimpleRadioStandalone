using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>
///     Characterisation tests for the TCP sync protocol: the exact JSON each message type puts on the wire,
///     and the numeric values of the enums that travel as numbers. Older clients, servers and third-party
///     tools (LotATC, overlays, ATIS plugins) depend on both, so any change here is a protocol change.
/// </summary>
[TestClass]
public class ProtocolGoldenTests
{
    private static string Wire(NetworkMessage message)
    {
        // the version comes from the host assembly, so pin it for the golden copy
        return Regex.Replace(message.Encode(), "\"Version\":\"[^\"]*\"", "\"Version\":\"TEST\"");
    }

    private static SRClientBase Client()
    {
        var radio = new PlayerRadioInfoBase { unit = "UH-1H", unitId = 16777474 };
        radio.ambient.abType = "uh1";
        radio.ambient.vol = 0.25f;
        radio.iff.control = Transponder.IFFControlMode.OVERLAY;
        radio.iff.mode1 = 12;
        radio.iff.mode3 = 4321;
        radio.iff.mode4 = true;
        radio.iff.mic = 2;
        radio.radios[0] = new RadioBase
            { freq = 100, modulation = Modulation.INTERCOM, Name = "INTERCOM", IntercomUnitId = 7 };
        radio.radios[1] = new RadioBase
            { freq = 251e6, modulation = Modulation.AM, enc = true, encKey = 7, Name = "AN/ARC-51BX", secFreq = 243e6 };
        radio.radios[2] = new RadioBase
            { freq = 30.025e6, modulation = Modulation.FM, retransmit = true, Name = "AN/ARC-131" };

        return new SRClientBase
        {
            ClientGuid = "ufYS_WlLVkmFPjqCgxz6GA",
            Name = "Pilot",
            Coalition = 2,
            Seat = 1,
            AllowRecord = true,
            RadioInfo = radio,
            LatLngPosition = new LatLngPosition { lat = 41.5, lng = 41.75, alt = 1234.5 },
        };
    }

    [TestMethod]
    public void MessageTypeNumbersAreStable()
    {
        // MsgType is sent as a number: these values are the protocol
        var expected = new Dictionary<string, int>
        {
            ["UPDATE"] = 0, ["PING"] = 1, ["SYNC"] = 2, ["RADIO_UPDATE"] = 3, ["SERVER_SETTINGS"] = 4,
            ["CLIENT_DISCONNECT"] = 5, ["VERSION_MISMATCH"] = 6, ["EXTERNAL_AWACS_MODE_PASSWORD"] = 7,
            ["EXTERNAL_AWACS_MODE_DISCONNECT"] = 8, ["GATEWAY_CLIENT_FULL_UPDATE"] = 9,
            ["GATEWAY_CLIENT_METADATA_UPDATE"] = 10, ["GATEWAY_CLIENT_DISCONNECT"] = 11,
        };

        var actual = new Dictionary<string, int>();
        foreach (NetworkMessage.MessageType t in Enum.GetValues(typeof(NetworkMessage.MessageType)))
            actual[t.ToString()] = (int)t;

        CollectionAssert.AreEquivalent(expected, actual);
    }

    [TestMethod]
    public void ModulationAndTransponderNumbersAreStable()
    {
        Assert.AreEqual(0, (int)Modulation.AM);
        Assert.AreEqual(1, (int)Modulation.FM);
        Assert.AreEqual(2, (int)Modulation.INTERCOM);
        Assert.AreEqual(3, (int)Modulation.DISABLED);
        Assert.AreEqual(4, (int)Modulation.HAVEQUICK);
        Assert.AreEqual(5, (int)Modulation.SATCOM);
        Assert.AreEqual(6, (int)Modulation.MIDS);
        Assert.AreEqual(7, (int)Modulation.SINCGARS);
        Assert.AreEqual(8, Enum.GetValues(typeof(Modulation)).Length);

        Assert.AreEqual(0, (int)Transponder.IFFControlMode.COCKPIT);
        Assert.AreEqual(1, (int)Transponder.IFFControlMode.OVERLAY);
        Assert.AreEqual(2, (int)Transponder.IFFControlMode.DISABLED);
        Assert.AreEqual(0, (int)Transponder.IFFStatus.OFF);
        Assert.AreEqual(1, (int)Transponder.IFFStatus.NORMAL);
        Assert.AreEqual(2, (int)Transponder.IFFStatus.IDENT);
    }

    [TestMethod]
    public void RadioUpdateWire()
    {
        Golden.AssertText("radio_update.json",
            Wire(new NetworkMessage { MsgType = NetworkMessage.MessageType.RADIO_UPDATE, Client = Client() }));
    }

    [TestMethod]
    public void UpdateWire()
    {
        var client = Client();
        client.RadioInfo = null; // UPDATE is metadata only
        Golden.AssertText("update.json",
            Wire(new NetworkMessage { MsgType = NetworkMessage.MessageType.UPDATE, Client = client }));
    }

    [TestMethod]
    public void SyncWire()
    {
        var second = Client();
        second.ClientGuid = "ekQoBgYx4U-XJIOL3g0CCA";
        second.Name = "Wingman";
        second.Coalition = 1;

        Golden.AssertText("sync.json", Wire(new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.SYNC,
            Clients = new List<SRClientBase> { Client(), second },
            ServerSettings = new Dictionary<string, string>
                { ["COALITION_AUDIO_SECURITY"] = "true", ["LOS_ENABLED"] = "false" },
        }));
    }

    [TestMethod]
    public void ServerSettingsWire()
    {
        Golden.AssertText("server_settings.json", Wire(new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.SERVER_SETTINGS,
            ServerSettings = new Dictionary<string, string>
                { ["SERVER_PORT"] = "5002", ["DISTANCE_ENABLED"] = "true", ["RADIO_EXPANSION"] = "false" },
        }));
    }

    [TestMethod]
    public void PingWire()
    {
        Golden.AssertText("ping.json",
            Wire(new NetworkMessage { MsgType = NetworkMessage.MessageType.PING, Client = Client() }));
    }

    [TestMethod]
    public void ClientDisconnectWire()
    {
        Golden.AssertText("client_disconnect.json",
            Wire(new NetworkMessage { MsgType = NetworkMessage.MessageType.CLIENT_DISCONNECT, Client = Client() }));
    }

    [TestMethod]
    public void VersionMismatchWire()
    {
        Golden.AssertText("version_mismatch.json",
            Wire(new NetworkMessage { MsgType = NetworkMessage.MessageType.VERSION_MISMATCH }));
    }

    [TestMethod]
    public void ExternalAwacsPasswordWire()
    {
        Golden.AssertText("eam_password.json", Wire(new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD,
            Client = Client(),
            ExternalAWACSModePassword = "blue-secret",
        }));
    }

    [TestMethod]
    public void ExternalAwacsDisconnectWire()
    {
        Golden.AssertText("eam_disconnect.json", Wire(new NetworkMessage
            { MsgType = NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_DISCONNECT, Client = Client() }));
    }

    [TestMethod]
    public void GatewayClientMessagesWire()
    {
        var client = Client();
        client.Gateway = true;
        client.GatewayClient = true;
        client.DISEntityId = 42;

        Golden.AssertText("gateway_full_update.json", Wire(new NetworkMessage
            { MsgType = NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE, Client = client }));
        Golden.AssertText("gateway_metadata_update.json", Wire(new NetworkMessage
            { MsgType = NetworkMessage.MessageType.GATEWAY_CLIENT_METADATA_UPDATE, Client = client }));
        Golden.AssertText("gateway_disconnect.json", Wire(new NetworkMessage
            { MsgType = NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT, Client = client }));
    }

    [TestMethod]
    public void EveryGoldenMessageDecodesAndReencodesIdentically()
    {
        foreach (var file in new[]
                 {
                     "radio_update.json", "update.json", "sync.json", "server_settings.json", "ping.json",
                     "client_disconnect.json", "version_mismatch.json", "eam_password.json", "eam_disconnect.json",
                     "gateway_full_update.json", "gateway_metadata_update.json", "gateway_disconnect.json",
                 })
        {
            var wire = Golden.ReadText(file);
            var decoded = NetworkMessage.Decode(wire);
            Assert.IsNotNull(decoded, file);
            Assert.AreEqual(wire, Wire(decoded), $"{file} does not survive a decode and re-encode");
        }
    }
}
