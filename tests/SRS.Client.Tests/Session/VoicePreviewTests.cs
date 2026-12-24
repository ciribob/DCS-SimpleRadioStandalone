using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Core.Voice;
using SRS.Protocol;
using SRS.Settings;
using SRS.Tests.Support;

namespace SRS.Client.Tests.Session;

[TestClass]
public class VoicePreviewTests
{
    private readonly FakeAudioBackend _devices = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("srs-preview").FullName + Path.DirectorySeparatorChar;

    [TestCleanup]
    public void DeleteFolder()
    {
        Directory.Delete(_folder, true);
    }

    [TestMethod]
    public void TheMicrophoneIsHeardOnTheSpeakers()
    {
        using var preview = new VoicePreview(new ClientSettingsStore(_folder), _devices);
        Assert.AreEqual(-100, preview.MicrophoneLevel);
        preview.StartSpeakers("headset");
        preview.StartMicrophone();
        CollectionAssert.AreEqual(new[] { "out headset 48000/1 80", "in default 16000" }, _devices.Opened);

        var samples = new short[Constants.MIC_SEGMENT_FRAMES * 10 + 7]; // not whole frames
        for (var i = 0; i < samples.Length; i++) samples[i] = (short)(8000 * Math.Sin(i * 2 * Math.PI * 440 / 16000));
        _devices.Captured(samples);
        Assert.IsGreaterThan(-40, preview.MicrophoneLevel);

        var heard = new float[48000 * 2 / 5];
        _devices.Source.Read(heard, 0, heard.Length);
        Assert.IsGreaterThan(-40, preview.SpeakerLevel);

        preview.Dispose();
        Assert.IsTrue(_devices.Streams.TrueForAll(stream => stream.Closed));
        Assert.AreEqual(-100, preview.MicrophoneLevel);
    }

    [TestMethod]
    public void ABrokenDeviceIsReportedByTheCallThatOpensIt()
    {
        _devices.Unplugged.Add("webcam");
        using var preview = new VoicePreview(new ClientSettingsStore(_folder), _devices);
        preview.StartSpeakers();
        Assert.ThrowsExactly<InvalidOperationException>(() => preview.StartMicrophone("webcam"));
    }
}
