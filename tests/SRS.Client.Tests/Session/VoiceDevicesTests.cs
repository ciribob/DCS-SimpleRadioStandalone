using System;
using System.IO;
using System.Net;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Core;
using SRS.Client.Core.Voice;
using SRS.Radios.State;
using SRS.Settings;
using SRS.Tests.Support;

namespace SRS.Client.Tests.Session;

/// <summary>A voice connected to devices, without real ones.</summary>
[TestClass]
public class VoiceDevicesTests
{
    private readonly FakeAudioBackend _backend = new();

    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "srs-voice-devices-" + Guid.NewGuid().ToString("N"));

    private VoiceDevices _devices;
    private ClientSession _session;
    private ClientSettingsStore _settings;
    private VoiceClient _voice;

    [TestInitialize]
    public void Start()
    {
        Directory.CreateDirectory(_folder);
        _settings = new ClientSettingsStore(_folder + Path.DirectorySeparatorChar);
        _session = new ClientSession(_settings);
        _voice = new VoiceClient(_session, new IPEndPoint(IPAddress.Loopback, 1));
        _devices = new VoiceDevices(_voice, _backend);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _devices.Dispose();
        _voice.Dispose();
        _settings.Dispose();
        Directory.Delete(_folder, true);
    }

    [TestMethod]
    public void EachDeviceIsOpenedAsChosen()
    {
        _devices.StartSpeakers("speakers");
        _devices.StartMicrophone();
        _devices.StartOwnVoice("recorder");

        CollectionAssert.AreEqual(new[] { "out speakers 48000/2 40", "in default 16000", "out recorder 48000/1 40" },
            _backend.Opened);
        Assert.IsTrue(_backend.Streams.TrueForAll(stream => stream.Started && !stream.Closed));

        _devices.Dispose();
        Assert.IsTrue(_backend.Streams.TrueForAll(stream => stream.Closed));
    }

    [TestMethod]
    public void AMicrophoneIsUnmutedOnce() // was known bug #254
    {
        _devices.StartMicrophone("headset");
        _backend.Streams[0].Fail();
        Assert.IsTrue(SpinWait.SpinUntil(() => _backend.Opened.Count == 2, 10000), "not opened again");

        CollectionAssert.AreEqual(new[] { "headset" }, _backend.Unmuted);
    }

    [TestMethod]
    public void TheMicrophoneReachesTheVoice()
    {
        _devices.StartMicrophone();
        Assert.AreEqual(-100, _voice.Microphone.Level);

        var loud = new short[640];
        Array.Fill<short>(loud, 8000);
        _backend.Captured(loud);
        Assert.IsTrue(_voice.Microphone.Level > -100);
    }

    [TestMethod]
    public void AnotherChoiceClosesTheOldDevice()
    {
        _devices.StartSpeakers("one");
        _devices.StartSpeakers("two");
        Assert.IsTrue(_backend.Streams[0].Closed);
        Assert.IsFalse(_backend.Streams[1].Closed);
    }

    [TestMethod]
    public void ADeviceThatDoesNotStartIsClosed()
    {
        _backend.Broken = true;
        Assert.Throws<InvalidOperationException>(() => _devices.StartSpeakers());
        Assert.IsTrue(_backend.Streams[0].Closed);
    }

    [TestMethod]
    public void AnUnpluggedDeviceIsReportedAndTheOthersGoOn()
    {
        Exception reported = null;
        _devices.Failed += ex => reported = ex;
        _devices.StartSpeakers();
        _devices.StartMicrophone();

        var unplugged = new IOException("unplugged");
        _backend.Streams[1].Fail(unplugged);
        Assert.AreSame(unplugged, reported);
        Assert.IsFalse(_backend.Streams[0].Closed);
    }

    [TestMethod]
    [DataRow("headset")] // was known bug #76
    [DataRow(null)] // was known bug #257
    public void NoOtherMicrophoneGoesLive(string chosen)
    {
        _backend.Default = "headset";
        _devices.StartMicrophone(chosen);
        _backend.Default = "webcam"; // what the system uses without the headset
        var loud = new short[640];
        Array.Fill<short>(loud, 8000);
        _backend.Captured(loud);
        _session.Player.Sending = new RadioSendingState { IsSending = true, SendingOn = 1 };

        _backend.Unplugged.Add("headset");
        _backend.Streams[0].Fail(new IOException("unplugged"));
        TestServer.WaitFor(() => _backend.Streams[0].Closed, "the end of it");
        Assert.IsFalse(_session.Player.Sending.IsSending, "the radio doesn't show as sending");
        Assert.AreEqual(-100, _voice.Microphone.Level);
        Thread.Sleep(1000);
        CollectionAssert.AreEqual(new[] { "in headset 16000" }, _backend.Opened);

        _backend.Unplugged.Remove("headset");
        TestServer.WaitFor(() => _backend.Streams.Count == 2 && _backend.Streams[1].Started, "the headset again");
        Assert.AreEqual("in headset 16000", _backend.Opened[1]);
    }

    [TestMethod]
    public void AnotherDefaultMicrophoneFollowsIfTheSystemDoesNotSayWhichItWas()
    {
        _devices.StartMicrophone();
        _backend.Streams[0].Fail(new IOException("unplugged"));
        TestServer.WaitFor(() => _backend.Streams.Count == 2 && _backend.Streams[1].Started, "the next default");
    }
}