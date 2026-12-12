using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

[TestClass]
public class RecordingConsentSyncTests
{
    [TestMethod]
    public void SRClientBase_MetaDataEquals_DetectsAllowRecordChangeWithNullPosition()
    {
        var a = new SRClientBase { ClientGuid = "client-1", AllowRecord = false, LatLngPosition = null };
        var b = new SRClientBase { ClientGuid = "client-1", AllowRecord = true, LatLngPosition = null };

        Assert.IsFalse(a.MetaDataEquals(b, true));

        b.AllowRecord = false;
        Assert.IsTrue(a.MetaDataEquals(b, true));
    }

    [TestMethod]
    public void NetworkMessage_JsonRoundTrip_PreservesAllowRecord()
    {
        var msg = new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.UPDATE,
            Client = new SRClientBase
            {
                ClientGuid = "client-1",
                Name = "Pilot",
                Coalition = 2,
                AllowRecord = true
            }
        };

        var json = msg.Encode().Trim();
        var decoded = JsonSerializer.Deserialize<NetworkMessage>(json, new JsonSerializerOptions { IncludeFields = true });

        Assert.IsNotNull(decoded);
        Assert.IsNotNull(decoded.Client);
        Assert.IsTrue(decoded.Client.AllowRecord);
    }

    [TestMethod]
    public void AudioRecordingManager_IsLocalRecordingPermitted_RequiresBothRecordAudioAndAllowRecording()
    {
        Assert.IsFalse(AudioRecordingManager.IsLocalRecordingPermitted(recordAudio: false, allowRecording: false));
        Assert.IsFalse(AudioRecordingManager.IsLocalRecordingPermitted(recordAudio: false, allowRecording: true));
        Assert.IsFalse(AudioRecordingManager.IsLocalRecordingPermitted(recordAudio: true, allowRecording: false));
        Assert.IsTrue(AudioRecordingManager.IsLocalRecordingPermitted(recordAudio: true, allowRecording: true));
    }
}
