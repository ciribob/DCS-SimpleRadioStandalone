using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio;

[TestClass]
public class AudioRecordingConsentTests
{
    private const string LocalGuid = "local-client";
    private const string RemoteGuid = "remote-client";

    [TestMethod]
    public void MasterDisabled_DisallowsRadioAndIntercom()
    {
        var client = new SRClientBase { ClientGuid = RemoteGuid, AllowRecord = false, AllowIntercomRecord = true };

        Assert.IsFalse(AudioRecordingManager.IsClientRecordingAllowed(client, 1, Modulation.AM, RemoteGuid, LocalGuid));
        Assert.IsFalse(AudioRecordingManager.IsClientRecordingAllowed(client, 0, Modulation.INTERCOM, RemoteGuid, LocalGuid));
        Assert.AreEqual("-", client.AllowRecordingStatus);
        Assert.AreEqual("-", client.AllowIntercomRecordingStatus);
    }

    [TestMethod]
    public void MasterEnabled_IntercomDisabled_AllowsRadioOnly()
    {
        var client = new SRClientBase { ClientGuid = RemoteGuid, AllowRecord = true, AllowIntercomRecord = false };

        Assert.IsTrue(AudioRecordingManager.IsClientRecordingAllowed(client, 1, Modulation.AM, RemoteGuid, LocalGuid));
        Assert.IsTrue(AudioRecordingManager.IsClientRecordingAllowed(client, 2, Modulation.FM, RemoteGuid, LocalGuid));
        Assert.IsFalse(AudioRecordingManager.IsClientRecordingAllowed(client, 0, Modulation.INTERCOM, RemoteGuid, LocalGuid));
        Assert.IsFalse(AudioRecordingManager.IsClientRecordingAllowed(client, 0, Modulation.AM, RemoteGuid, LocalGuid));
        Assert.IsFalse(AudioRecordingManager.IsClientRecordingAllowed(client, 1, Modulation.INTERCOM, RemoteGuid, LocalGuid));
        Assert.AreEqual("R", client.AllowRecordingStatus);
        Assert.AreEqual("-", client.AllowIntercomRecordingStatus);
    }

    [TestMethod]
    public void MasterEnabled_IntercomEnabled_AllowsRadioAndIntercom()
    {
        var client = new SRClientBase { ClientGuid = RemoteGuid, AllowRecord = true, AllowIntercomRecord = true };

        Assert.IsTrue(AudioRecordingManager.IsClientRecordingAllowed(client, 1, Modulation.AM, RemoteGuid, LocalGuid));
        Assert.IsTrue(AudioRecordingManager.IsClientRecordingAllowed(client, 0, Modulation.INTERCOM, RemoteGuid, LocalGuid));
        Assert.AreEqual("R", client.AllowRecordingStatus);
        Assert.AreEqual("ICS", client.AllowIntercomRecordingStatus);
    }

    [TestMethod]
    public void LocalClientOwnAudio_RespectsLocalConsentSettings()
    {
        var client = new SRClientBase { ClientGuid = LocalGuid, AllowRecord = false, AllowIntercomRecord = false };

        Assert.IsFalse(AudioRecordingManager.IsClientRecordingAllowed(client, 1, Modulation.AM, LocalGuid, LocalGuid, localAllowRecord: false, localAllowIntercomRecord: true));
        Assert.IsFalse(AudioRecordingManager.IsClientRecordingAllowed(client, 0, Modulation.INTERCOM, LocalGuid, LocalGuid, localAllowRecord: false, localAllowIntercomRecord: true));

        Assert.IsTrue(AudioRecordingManager.IsClientRecordingAllowed(client, 1, Modulation.AM, LocalGuid, LocalGuid, localAllowRecord: true, localAllowIntercomRecord: false));
        Assert.IsFalse(AudioRecordingManager.IsClientRecordingAllowed(client, 0, Modulation.INTERCOM, LocalGuid, LocalGuid, localAllowRecord: true, localAllowIntercomRecord: false));

        Assert.IsTrue(AudioRecordingManager.IsClientRecordingAllowed(client, 0, Modulation.INTERCOM, LocalGuid, LocalGuid, localAllowRecord: true, localAllowIntercomRecord: true));

        Assert.IsFalse(AudioRecordingManager.IsPlayerRecordingAllowed(1, allowRecord: false, allowIntercomRecord: true));
        Assert.IsTrue(AudioRecordingManager.IsPlayerRecordingAllowed(1, allowRecord: true, allowIntercomRecord: false));
        Assert.IsFalse(AudioRecordingManager.IsPlayerRecordingAllowed(0, allowRecord: true, allowIntercomRecord: false));
        Assert.IsTrue(AudioRecordingManager.IsPlayerRecordingAllowed(0, allowRecord: true, allowIntercomRecord: true));
    }

    [TestMethod]
    public void SRClientBase_MetaDataEqualsAndDeepClone_PreserveAllowIntercomRecord()
    {
        var original = new SRClientBase
        {
            ClientGuid = RemoteGuid,
            Name = "Pilot",
            Coalition = 2,
            Seat = 0,
            AllowRecord = true,
            AllowIntercomRecord = true
        };

        var clone = original.DeepClone();
        Assert.IsTrue(clone.AllowIntercomRecord);
        Assert.IsTrue(original.MetaDataEquals(clone, false));

        clone.AllowIntercomRecord = false;
        Assert.IsFalse(original.MetaDataEquals(clone, false));
    }

    [TestMethod]
    public void SRClientBase_MetaDataEquals_NullLatLngPosition_IsSafe()
    {
        var a = new SRClientBase { ClientGuid = RemoteGuid, AllowRecord = true, AllowIntercomRecord = false, LatLngPosition = null };
        var b = new SRClientBase { ClientGuid = RemoteGuid, AllowRecord = true, AllowIntercomRecord = false, LatLngPosition = null };
        var c = new SRClientBase { ClientGuid = RemoteGuid, AllowRecord = true, AllowIntercomRecord = true, LatLngPosition = new LatLngPosition() };

        Assert.IsTrue(a.MetaDataEquals(b, true));
        Assert.IsFalse(a.MetaDataEquals(c, true));
    }

    [TestMethod]
    public void NetworkMessage_JsonRoundTrip_PreservesAllowRecordAndAllowIntercomRecord()
    {
        var msg = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.UPDATE,
            Client = new SRClientBase
            {
                ClientGuid = RemoteGuid,
                Name = "Pilot",
                Coalition = 2,
                AllowRecord = true,
                AllowIntercomRecord = true
            }
        };

        var json = msg.Encode().Trim();
        var decoded = JsonSerializer.Deserialize<NetworkMessage>(json, new JsonSerializerOptions { IncludeFields = true });

        Assert.IsNotNull(decoded);
        Assert.IsNotNull(decoded.Client);
        Assert.IsTrue(decoded.Client.AllowRecord);
        Assert.IsTrue(decoded.Client.AllowIntercomRecord);
    }
}
