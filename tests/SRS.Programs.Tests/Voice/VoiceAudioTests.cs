using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.Receiving;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;
using SRS.Settings.Input;

namespace SRS.Programs.Tests.Voice;

/// <summary>Real audio from the microphone to the packets, and from packets to the speakers.</summary>
[TestClass]
[DoNotParallelize]
public class VoiceAudioTests
{
    // silence is -100. The noise suppression takes this artificial voice for noise after a second or two
    private const float Audible = -70;
    private VoiceDriver _voice;

    [TestInitialize]
    public void Init()
    {
        _voice = new VoiceDriver();
        _voice.Change(r => r.radios[0] = new Radio { freq = 100, modulation = Modulation.INTERCOM });
        _voice.Change(r => r.radios[1] = new Radio { freq = 251e6, modulation = Modulation.AM });
        _voice.Change(r => r.selected = 1);
        _voice.Change(r => r.LastUpdate = MonotonicClock.Ticks);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _voice.Dispose();
    }

    [TestMethod]
    public void TheIntercomTonesCanBeSilent() // was known bug #244
    {
        var tones = new SRS.Audio.RadioSounds().Effects;
        Assert.AreEqual("INTERCOM_TRANS_START_SILENT.wav", tones.IntercomStart("intercom_trans_start_silent.wav").FileName);
        Assert.AreEqual("INTERCOM_TRANS_END_SILENT.wav", tones.IntercomEnd("INTERCOM_TRANS_END_SILENT.wav").FileName);
        Assert.HasCount(2, tones.IntercomTransmissionStart);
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
    public void NothingIsSentWithoutPTT()
    {
        _voice.Capture(Microphone(1000, true));

        Thread.Sleep(200);
        Assert.IsEmpty(_voice.Sent);
        Assert.IsGreaterThan(Audible, _voice.MicrophoneLevel, "the level still shows");
    }

    [TestMethod]
    public void AHotIntercomMicrophoneOnlySendsSpeechWithVOX()
    {
        _voice.Change(r => r.intercomHotMic = true);
        _voice.Settings(s => s with { VOX = true, VOXMinimumTime = 0 });

        _voice.Capture(Microphone(1000, false));
        Thread.Sleep(200);
        Assert.IsEmpty(_voice.Sent, "silence");

        _voice.Capture(Microphone(1000, true));
        var sent = Sent(10);
        Assert.IsTrue(sent.All(p => p.Modulations.Single() == (byte)Modulation.INTERCOM));
    }

    [TestMethod]
    public void QuietSpeechIsBelowTheVOXLevel()
    {
        _voice.Change(r => r.intercomHotMic = true);
        _voice.Settings(s => s with { VOX = true, VOXMinimumTime = 0, VOXMinimumDb = 0 });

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
        _voice.Press();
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
                ClientGuid = ShortGuid.Decode(sender.PadRight(22, '-')),
                OriginalClientGuid = ShortGuid.Decode(sender.PadRight(22, '-')),
                EncodedAudio = packet.AudioPart1Bytes,
                PacketNumber = packet.PacketNumber, Ambient = new Ambient(),
                Receivers =
                [
                    new ClientAudioReceiver
                    {
                        ReceivedRadio = 1, Frequency = 251e6, Modulation = Modulation.AM, Volume = 1, Decryptable = true
                    }
                ]
            });
    }

    private List<UDPVoicePacket> Sent(int atLeast)
    {
        Assert.IsTrue(SpinWait.SpinUntil(() => _voice.Sent.Count >= atLeast, 5000), $"{_voice.Sent.Count} packets");
        Thread.Sleep(100);
        return _voice.Sent;
    }

    private static float Loudness(float[] samples) => MathF.Sqrt(samples.Average(sample => sample * sample));

    /// <summary>Something like a voice, or a little noise, in buffers of 10 ms: 16 kHz, mono.</summary>
    private static IEnumerable<float[]> Microphone(int milliseconds, bool speech)
    {
        var random = new Random(1);
        for (var t = 0; t < milliseconds / 10; t++)
        {
            var buffer = new float[160];
            for (var i = 0; i < 160; i++)
            {
                var time = (t * 160 + i) / 16000.0;
                var sample = (random.NextDouble() - 0.5) * 0.0002;
                if (speech)
                    for (var harmonic = 1; harmonic < 20; harmonic++)
                        sample += Math.Sin(2 * Math.PI * harmonic * (140 * time + 2 * Math.Sin(6 * time))) / harmonic
                                  * 0.12 * (1 + Math.Sin(2 * Math.PI * 4 * time));
                buffer[i] = (float)sample;
            }

            yield return buffer;
        }
    }
}