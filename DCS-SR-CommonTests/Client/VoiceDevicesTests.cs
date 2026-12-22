using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using Ciribob.DCS.SimpleRadio.Standalone.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Client;

/// <summary>A voice connected to devices, without real ones.</summary>
[TestClass]
public class VoiceDevicesTests
{
    private readonly FakeBackend _backend = new();

    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "srs-voice-devices-" + Guid.NewGuid().ToString("N"));

    private VoiceDevices _devices;
    private ClientSettingsStore _settings;
    private VoiceClient _voice;

    [TestInitialize]
    public void Start()
    {
        Directory.CreateDirectory(_folder);
        _settings = new ClientSettingsStore(_folder + Path.DirectorySeparatorChar);
        _voice = new VoiceClient(new ClientSession(_settings), new IPEndPoint(IPAddress.Loopback, 1));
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

    private sealed class FakeBackend : IAudioBackend
    {
        public List<string> Opened { get; } = [];
        public List<FakeStream> Streams { get; } = [];
        public AudioCaptured Captured { get; private set; }
        public bool Broken { get; set; }

        public IReadOnlyList<AudioDevice> Inputs()
        {
            return [];
        }

        public IReadOnlyList<AudioDevice> Outputs()
        {
            return [];
        }

        public IAudioStream OpenInput(string deviceId, int sampleRate, AudioCaptured captured)
        {
            Captured = captured;
            return Open($"in {deviceId ?? "default"} {sampleRate}");
        }

        public IAudioStream OpenOutput(string deviceId, ISampleProvider source, TimeSpan buffer)
        {
            var format = source.WaveFormat;
            return Open(
                $"out {deviceId ?? "default"} {format.SampleRate}/{format.Channels} {buffer.TotalMilliseconds}");
        }

        private FakeStream Open(string what)
        {
            Opened.Add(what);
            var stream = new FakeStream(Broken);
            Streams.Add(stream);
            return stream;
        }
    }

    private sealed class FakeStream(bool broken) : IAudioStream
    {
        public bool Started { get; private set; }
        public bool Closed { get; private set; }
        public event Action<Exception> Failed;

        public void Start()
        {
            if (broken) throw new InvalidOperationException("broken");
            Started = true;
        }

        public void Dispose()
        {
            Closed = true;
        }

        public void Fail(Exception ex)
        {
            Failed?.Invoke(ex);
        }
    }
}