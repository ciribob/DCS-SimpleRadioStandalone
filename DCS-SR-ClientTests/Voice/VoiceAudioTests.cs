using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.Voice;

/// <summary>Real audio from the microphone to the packets, and from packets to the speakers.</summary>
[TestClass]
[DoNotParallelize]
public class VoiceAudioTests
{
    // silence is -100. The noise suppression takes this artificial voice for noise after a second or two
    private const float Audible = -50;
    private VoiceDriver _voice;

    [TestInitialize]
    public void Init()
    {
        _voice = new VoiceDriver();
        _voice.Radios.radios[0] = new Radio { freq = 100, modulation = Modulation.INTERCOM };
        _voice.Radios.radios[1] = new Radio { freq = 251e6, modulation = Modulation.AM };
        _voice.Radios.selected = 1;
        _voice.Radios.LastUpdate = MonotonicClock.Ticks;
    }

    [TestCleanup]
    public void Cleanup()
    {
        _voice.Dispose();
    }

    [TestMethod]
    public void TheMicrophoneIsSentInFramesOf40Milliseconds()
    {
        _voice.Press(InputBinding.Ptt);
        _voice.Capture(Microphone(2000, true));

        var sent = Sent(45);
        Assert.IsInRange(45, 50, sent.Count);
        CollectionAssert.AreEqual(Enumerable.Range(1, sent.Count).ToList(),
            sent.Select(p => (int)p.PacketNumber).ToList());
        Assert.IsGreaterThan(Audible, _voice.MicrophoneLevel);
    }

    [TestMethod]
    public void NothingIsSentWithoutPtt()
    {
        _voice.Capture(Microphone(1000, true));

        Thread.Sleep(200);
        Assert.IsEmpty(_voice.Sent);
        Assert.IsGreaterThan(Audible, _voice.MicrophoneLevel, "the level still shows");
    }

    [TestMethod]
    public void AHotIntercomMicrophoneOnlySendsSpeechWithVox()
    {
        _voice.Radios.intercomHotMic = true;
        _voice.Settings(s => s with { Vox = true, VoxMinimumTime = 0 });

        _voice.Capture(Microphone(1000, false));
        Thread.Sleep(200);
        Assert.IsEmpty(_voice.Sent, "silence");

        _voice.Capture(Microphone(1000, true));
        var sent = Sent(10);
        Assert.IsTrue(sent.All(p => p.Modulations.Single() == (byte)Modulation.INTERCOM));
    }

    [TestMethod]
    public void QuietSpeechIsBelowTheVoxLevel()
    {
        _voice.Radios.intercomHotMic = true;
        _voice.Settings(s => s with { Vox = true, VoxMinimumTime = 0, VoxMinimumDb = 0 });

        _voice.Capture(Microphone(1000, true));

        Thread.Sleep(200);
        Assert.IsEmpty(_voice.Sent);
    }

    [TestMethod]
    public void EverySenderIsHeardUntilTheyLeave()
    {
        _voice.Press(InputBinding.Ptt);
        _voice.Capture(Microphone(2000, true));
        var packets = Sent(45);
        _voice.StartMixing();
        Assert.AreEqual(0f, Loudness(_voice.Hear(200)), "nobody talks");

        Play(packets, "Anna");
        Assert.IsGreaterThan(0.001f, Loudness(_voice.Hear(600)), "Anna");

        _voice.RemoveSender("Anna");
        _voice.Hear(1500);
        Play(packets, "Ben");
        Assert.IsGreaterThan(0.001f, Loudness(_voice.Hear(600)), "Ben");
    }

    [TestMethod]
    public void SomeoneTheClientDoesNotKnowYetIsHeard() // was bug #69
    {
        _voice.Press(InputBinding.Ptt);
        _voice.Capture(Microphone(2000, true));
        var packets = Sent(45);
        _voice.Press();
        _voice.Sending.IsSending = false;

        foreach (var packet in packets.Skip(5).Take(20))
        {
            packet.GuidBytes = packet.OriginalClientGuidBytes =
                System.Text.Encoding.ASCII.GetBytes("Stranger--------------");
            _voice.Receive(packet);
        }

        Assert.IsTrue(SpinWait.SpinUntil(() => _voice.Played.Count == 20, 5000));
        _voice.StartMixing();
        while (_voice.Played.TryDequeue(out var audio)) _voice.Play(audio);
        Assert.IsGreaterThan(0.001f, Loudness(_voice.Hear(600)));
    }

    private void Play(List<UDPVoicePacket> packets, string sender)
    {
        foreach (var packet in packets.Skip(5).Take(20))
            _voice.Play(new ClientAudio
            {
                ClientGuid = sender, OriginalClientGuid = sender, EncodedAudio = packet.AudioPart1Bytes,
                PacketNumber = packet.PacketNumber, ReceivedRadio = 1, Frequency = 251e6,
                Modulation = (short)Modulation.AM,
                Volume = 1, Decryptable = true, ReceiveTime = MonotonicClock.Ticks, Ambient = new Ambient()
            });
    }

    private List<UDPVoicePacket> Sent(int atLeast)
    {
        Assert.IsTrue(SpinWait.SpinUntil(() => _voice.Sent.Count >= atLeast, 5000), $"{_voice.Sent.Count} packets");
        Thread.Sleep(100);
        return _voice.Sent;
    }

    private static float Loudness(float[] samples) => MathF.Sqrt(samples.Average(sample => sample * sample));

    /// <summary>Something like a voice, or a little noise, in buffers of 10 ms: 48 kHz, stereo.</summary>
    private static IEnumerable<float[]> Microphone(int milliseconds, bool speech)
    {
        var random = new Random(1);
        for (var t = 0; t < milliseconds / 10; t++)
        {
            var buffer = new float[960];
            for (var i = 0; i < 480; i++)
            {
                var time = (t * 480 + i) / 48000.0;
                var sample = (random.NextDouble() - 0.5) * 0.0002;
                if (speech)
                    for (var harmonic = 1; harmonic < 20; harmonic++)
                        sample += Math.Sin(2 * Math.PI * harmonic * (140 * time + 2 * Math.Sin(6 * time))) / harmonic
                                  * 0.12 * (1 + Math.Sin(2 * Math.PI * 4 * time));
                buffer[2 * i] = buffer[2 * i + 1] = (float)sample;
            }

            yield return buffer;
        }
    }
}