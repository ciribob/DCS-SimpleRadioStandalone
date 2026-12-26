using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.ExternalAudio.Client;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Tests.Support;

namespace SRS.Programs.Tests.ExternalAudio;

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

    [TestMethod]
    [DataRow("251.0", "FM,AM")]
    [DataRow("251.0,252.0", "FM")]
    public async Task AWrongNumberOfModulationsIsStillSent(string frequencies, string modulations) // was known bug #189
    {
        using var server = new RecordingServer();
        // the file isn't there, so it ends with an error, but only after joining
        Assert.AreEqual(1, await MainAsync($"--file=nosuchfile.mp3 --freqs={frequencies} --modulations={modulations} " +
                                           $"--coalition=1 --port={server.Endpoint.Port}"));
        Assert.AreEqual(Modulation.FM, server.Messages[0].Client.RadioInfo.radios[1].modulation);
    }

    private static Task<int> MainAsync(string args)
    {
        return Program.Main(args.Split(' ')).WaitAsync(TimeSpan.FromSeconds(15));
    }

    private static Task<bool> RunAsync(int port)
    {
        return new ExternalAudioClient([251e6, 30e6], [Modulation.FM, Modulation.AM], new Program.Options
        {
            File = "nosuchfile.mp3", Gender = "female", Name = "Robot", Coalition = 1, Port = port, Record = true,
            UnitId = 777, AmbientCockpit = " UH1", AmbientCockpitVolume = 0.5f, Latitude = 41.5, Longitude = 42.5
        }).RunAsync().WaitAsync(TimeSpan.FromSeconds(15));
    }
}