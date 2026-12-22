using System;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Ciribob.DCS.SimpleRadio.Standalone.ExternalAudioClient.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExternalAudio = Ciribob.DCS.SimpleRadio.Standalone.ExternalAudioClient.Client.ExternalAudioClient;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.Gateway;

/// <summary>External Audio is started by scripts, so it has to end whatever happens.</summary>
[TestClass]
public class ExternalAudioTests
{
    [TestMethod]
    public async Task AFileThatIsNotThereEndsIt()
    {
        using var server = new RecordingServer();
        Assert.IsFalse(await RunAsync(server.Endpoint.Port));

        Assert.HasCount(1, server.Messages);
        var self = server.Messages[0].Client;
        Assert.AreEqual(NetworkMessage.MessageType.SYNC, server.Messages[0].MsgType);
        Assert.AreEqual("Robot", self.Name);
        Assert.AreEqual(1, self.Coalition);
        Assert.IsTrue(self.AllowRecord);
        Assert.AreEqual(42.5, self.LatLngPosition.lng);
        Assert.AreEqual(777u, self.RadioInfo.unitId);
        Assert.AreEqual("uh1", self.RadioInfo.ambient.abType);
        Assert.AreEqual(251e6, self.RadioInfo.radios[1].freq);
        Assert.AreEqual(Modulation.FM, self.RadioInfo.radios[1].modulation);
        Assert.AreEqual(Modulation.DISABLED, self.RadioInfo.radios[2].modulation);
    }

    [TestMethod]
    public async Task NoServerEndsIt()
    {
        int port;
        using (var server = new RecordingServer())
        {
            port = server.Endpoint.Port;
        }

        Assert.IsFalse(await RunAsync(port));
    }

    private static Task<bool> RunAsync(int port)
    {
        return new ExternalAudio([251e6, 30e6], [Modulation.FM, Modulation.AM], new Program.Options
        {
            File = "nosuchfile.mp3", Gender = "female", Name = "Robot", Coalition = 1, Port = port, Record = true,
            UnitId = 777, AmbientCockpit = " UH1", AmbientCockpitVolume = 0.5f, Latitude = 41.5, Longitude = 42.5
        }).RunAsync().WaitAsync(TimeSpan.FromSeconds(15));
    }
}