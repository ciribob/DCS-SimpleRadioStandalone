using System.Collections.Generic;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>
/// NetworkMessage.Decode (source-generated metadata first, reflection fallback) must read the wire format
/// exactly as the previous reflection-only decode did, for clients and servers that mix the two.
/// </summary>
[TestClass]
public class NetworkMessageDecodeTests
{
    // how messages were decoded before NetworkMessage.Decode. Also used to write both results out for comparison.
    private static readonly JsonSerializerOptions Reflection = new() { IncludeFields = true };

    private static SRClientBase FullClient(string guid, string name, int coalition, uint unitId)
    {
        var radio = new PlayerRadioInfoBase { unit = "UH-1H", unitId = unitId };
        radio.ambient.abType = "uh1";
        radio.ambient.vol = 0.3f;
        radio.iff.control = Transponder.IFFControlMode.COCKPIT;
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
            ClientGuid = guid,
            Name = name,
            Coalition = coalition,
            Seat = 1,
            AllowRecord = true,
            RadioInfo = radio,
            LatLngPosition = new LatLngPosition { lat = 41.5, lng = 41.75, alt = 1234.5 },
            Gateway = true,
            GatewayClient = true,
            DISEntityId = 42,
        };
    }

    private static void AssertSameDecode(string wire)
    {
        var before = JsonSerializer.Deserialize<NetworkMessage>(wire, Reflection);
        var after = NetworkMessage.Decode(wire);
        Assert.IsNotNull(after);
        Assert.AreEqual(JsonSerializer.Serialize(before, Reflection), JsonSerializer.Serialize(after, Reflection));
    }

    [TestMethod]
    public void DecodesClientUpdateLikeReflection()
    {
        var wire = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.RADIO_UPDATE,
            Client = FullClient("ufYS_WlLVkmFPjqCgxz6GA", "Pilot", 2, 16777474),
        }.Encode();

        AssertSameDecode(wire);

        var decoded = NetworkMessage.Decode(wire);
        Assert.AreEqual(NetworkMessage.MessageType.RADIO_UPDATE, decoded.MsgType);
        Assert.AreEqual(16777474u, decoded.Client.RadioInfo.unitId);
        Assert.AreEqual(251e6, decoded.Client.RadioInfo.radios[1].freq);
        Assert.AreEqual((byte)7, decoded.Client.RadioInfo.radios[1].encKey);
        Assert.IsTrue(decoded.Client.RadioInfo.radios[1].enc);
        Assert.AreEqual("anarc51bx", decoded.Client.RadioInfo.radios[1].Name); // Name is normalised on set
        Assert.AreEqual(1, decoded.Client.Seat);
        Assert.AreEqual(41.75, decoded.Client.LatLngPosition.lng);
    }

    [TestMethod]
    public void DecodesSyncLikeReflection()
    {
        var wire = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.SYNC,
            Clients = new List<SRClientBase>
            {
                FullClient("ufYS_WlLVkmFPjqCgxz6GA", "Pilot", 2, 16777474),
                FullClient("ekQoBgYx4U-XJIOL3g0CCA", "[DCS] Wingman", 1, 16777475),
            },
            ServerSettings = new Dictionary<string, string>
                { ["COALITION_AUDIO_SECURITY"] = "true", ["LOS_ENABLED"] = "false" },
            ExternalAWACSModePassword = "x",
        }.Encode();

        AssertSameDecode(wire);
    }

    [TestMethod]
    public void DecodesHandWrittenAndUnknownFieldsLikeReflection()
    {
        // as other SRS versions might send it: fields missing, extra fields, numbers in other forms
        const string wire = """
                            {"Version":"2.4.0.0","MsgType":2,"Future":{"a":1},"Client":{"ClientGuid":"abc","Name":"Old client","Coalition":1,
                             "RadioInfo":{"unit":"F-16C_50","unitId":5,"radios":[{"freq":1.0,"modulation":2},{"freq":2.51E8,"modulation":0,"enc":true,"encKey":3}],
                             "iff":{"control":0,"mode3":1200}},"LatLngPosition":{"lat":1,"lng":2,"alt":3}}}
                            """;

        AssertSameDecode(wire);
    }

    [TestMethod]
    public void AnAmbientFromAnOlderVersionStaysAsItIs()
    {
        var message = NetworkMessage.Decode(
            """{"Client":{"RadioInfo":{"ambient":{"abType":"uh1","vol":0.15}}},"MsgType":3}""");
        var ambient = message.Client.RadioInfo.ambient;

        Assert.AreEqual("uh1", ambient.abType);
        Assert.AreEqual(0.15f, ambient.vol);
        Assert.IsNull(ambient.engineOn);
        Assert.IsNull(ambient.open);
        Assert.DoesNotContain("engineOn", message.Encode(), "and it is passed on like that");
    }

    [TestMethod]
    public void AChangeOfTheCockpitIsSent()
    {
        var before = new Ambient { abType = "uh1", vol = 0.15f, engineOn = true, open = false };
        Assert.AreEqual(before, before.Copy());

        var stopped = before.Copy();
        stopped.engineOn = false;
        Assert.AreNotEqual(before, stopped);

        var opened = before.Copy();
        opened.open = true;
        Assert.AreNotEqual(before, opened);

        var decoded = NetworkMessage.Decode(new NetworkMessage
        {
            Client = new SRClientBase { RadioInfo = new PlayerRadioInfoBase { ambient = opened } },
        }.Encode());
        Assert.AreEqual(opened, decoded.Client.RadioInfo.ambient);
    }
}
