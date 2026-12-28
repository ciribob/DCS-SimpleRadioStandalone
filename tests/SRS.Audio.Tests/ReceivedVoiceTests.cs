using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;
using SRS.Audio.Codecs;
using SRS.Audio.Mixing;
using SRS.Audio.Receiving;
using SRS.Audio.Recording;
using SRS.Audio.ThirdParty.Opus;
using SRS.Audio.ThirdParty.Opus.Core;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Tests.Support;

namespace SRS.Audio.Tests;

/// <summary>A voice from the network to the speakers: decoding, jitter buffer, effects and mixing.</summary>
[TestClass]
public class ReceivedVoiceTests
{
    private const string Sender = "ufYS_WlLVkmFPjqCgxz6GA";
    private const int Radio = 1;

    private static readonly RadioEffectOptions Plain = new()
    {
        EffectsRatio = 0, RadioRxStartEffect = false, RadioRxEndEffect = false, RadioTxStartEffect = false,
        RadioTxEndEffect = false, RadioBackgroundNoise = false
    };

    [TestMethod]
    public void AVoiceIsHeardForAsLongAsItLasts()
    {
        using var client = new Listener(Plain);
        client.Receive(25); // one second

        var heard = client.Listen(40);
        Assert.AreEqual(0.2 / Math.Sqrt(2), Loudness(heard.Skip(4800).Take(33600)), 0.03);
        Assert.AreEqual(1.0, heard.Count(sample => Math.Abs(sample) > 0.001) / 48000.0, 0.1, "seconds");
    }

    [TestMethod]
    public void MidsHasNoStartTone() // was known bug #44
    {
        var tones = Plain with
        {
            RadioRxStartEffect = true, MidsRadioEffect = true, RadioStartSound = "RADIO_TRANS_START_ALTERNATE.wav"
        };
        Assert.AreEqual(0.2, SecondsHeard(Plain, Modulation.AM), 0.05, "no tones");
        Assert.IsTrue(SecondsHeard(tones, Modulation.AM) > 0.25, "AM starts with a tone");
        Assert.AreEqual(0.2, SecondsHeard(tones, Modulation.MIDS), 0.05, "MIDS");
    }

    /// <summary>What came during the tone used to be mixed on top of each other.</summary>
    [TestMethod]
    [DataRow(480)]
    [DataRow(1920)]
    public void TheVoiceFollowsTheWholeTone(int read)
    {
        // 148 ms
        using var tone = new Listener(Plain with { RadioRxStartEffect = true, RadioStartSound = "RADIO_TRANS_START_ALTERNATE.wav" });
        using var voice = new Listener(Plain);
        tone.Receive(10);
        voice.Receive(10);
        var with = tone.Listen(38400 / read, read);
        var without = voice.Listen(38400 / read, read);

        var length = tone.Context.Sounds.Effects.RadioStart("RADIO_TRANS_START_ALTERNATE.wav").AudioEffectFloat.Length;
        Assert.IsGreaterThan(7000, length);
        // the volume changes where a buffer ends, so those of the two can differ a little
        for (var i = 0; i < 19200; i++) Assert.AreEqual(without[i], with[i + length], 0.02f, $"sample {i}");
    }

    private static double SecondsHeard(RadioEffectOptions profile, Modulation modulation)
    {
        using var client = new Listener(profile);
        client.Receive(5, modulation);
        return client.Listen(40).Count(sample => Math.Abs(sample) > 0.0005) / 48000.0;
    }

    [TestMethod]
    [DataRow("mp3")]
    [DataRow("flac")]
    [DataRow("ogg")]
    [DataRow("opus")]
    public void AVoiceIsRecorded(string format)
    {
        if (!RecordingOptions.Formats.Contains(format)) Assert.Inconclusive("Needs libsndfile");
        var before = Recordings(format);
        using var client = new Listener(Plain);
        client.Context.Recording = new RecordingOptions
        {
            RecordAudio = true, RecordingFormat = format, SingleFileMixdown = true
        };
        client.Context.Clients[Sender] = new ClientData { ClientGuid = Sender, AllowRecord = true };

        client.Recording.Start("me");
        client.Receive(25);
        client.Listen(40);
        Thread.Sleep(1200); // it looks for audio twice a second
        client.Recording.Stop();

        var files = Recordings(format).Except(before).ToList();
        Assert.AreEqual(1, files.Count);
        Assert.IsTrue(new FileInfo(files[0]).Length > 2000, $"{new FileInfo(files[0]).Length} bytes");
        File.Delete(files[0]);
    }

    [TestMethod]
    [DataRow("mp3")]
    [DataRow("flac")]
    [DataRow("ogg")]
    [DataRow("opus")]
    public void TheLastWordsAreRecorded(string format) // was known bug #164
    {
        if (!RecordingOptions.Formats.Contains(format)) Assert.Inconclusive("Needs libsndfile");
        var before = Recordings(format);
        using var client = new Listener(Plain);
        client.Context.Recording = new RecordingOptions
        {
            RecordAudio = true, RecordingFormat = format, SingleFileMixdown = true
        };

        client.Recording.Start("me");
        var tone = Enumerable.Range(0, 48000).Select(i => (float)Math.Sin(i * 0.05) * 0.3f).ToArray();
        client.Recording.AppendPlayerAudio(tone.AsSpan(0, 4800), Radio);
        Thread.Sleep(700); // it looks for audio twice a second
        client.Recording.AppendPlayerAudio(tone, Radio);
        client.Recording.Stop();

        var file = Recordings(format).Except(before).Single();
        // a tenth of a second is far less than this
        Assert.IsGreaterThan(5000, new FileInfo(file).Length);
        File.Delete(file);
    }

    [TestMethod]
    public void ARecordingThatCannotBeWrittenDoesNotEndTheProgram() // was known bug #164
    {
        using var client = new Listener(Plain);
        client.Context.Recording = new RecordingOptions
        {
            RecordAudio = true, RecordingFormat = "none of these"
        };

        // what goes wrong on the thread of the recording would end this test run
        client.Recording.Start("me");
        client.Recording.Stop();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HowMuchADeviceReadsAtOnceMakesNoDifference(bool clean) // was known bug #81
    {
        using var usual = new Listener(Plain, clean);
        using var odd = new Listener(Plain, clean);
        usual.Receive(25);
        odd.Receive(25);

        var expected = usual.Listen(90, 480);
        var actual = odd.Listen(97, 441);
        var difference = Enumerable.Range(0, 42000).Max(i => Math.Abs(expected[i] - actual[i]));
        Assert.IsLessThan(0.001f, difference);
    }

    [TestMethod]
    public void OurOwnVoiceIsNotLateAfterTalkingOnAnotherRadio() // was known bug #127
    {
        using var client = new Listener(Plain);
        for (var packet = 0; packet < 40; packet++)
        {
            var other = packet is >= 20 and < 23;
            var played = client.TalkAndRead(packet, other ? 2 : Radio);
            if (packet > 2) Assert.IsGreaterThan(0.05, played.Length == 0 ? 0 : Loudness(played), $"packet {packet}");
        }
    }

    [TestMethod]
    public void ALostPacketPlaysTheTones() // known bug #87, as in 2.5.0.0 until it is improved
    {
        var without = Talk(Plain);
        var with = Talk(Plain with { RadioRxEndEffect = true });
        CollectionAssert.AreNotEqual(without, with);
        return;

        List<float> Talk(RadioEffectOptions profile)
        {
            using var client = new Listener(profile);
            var heard = new List<float>();
            for (var packet = 0; packet < 60; packet++)
            {
                client.Receive(1, first: packet, lost: packet % 25 == 24);
                heard.AddRange(client.Listen(4, 480));
            }

            Assert.IsGreaterThan(0.05, Loudness(heard));
            return heard;
        }
    }

    private static List<string> Recordings(string format)
    {
        return Directory.Exists("Recordings")
            ? Directory.GetFiles("Recordings", "*." + format).ToList()
            : new List<string>();
    }

    private static double Loudness(IEnumerable<float> audio)
    {
        return Math.Sqrt(audio.Average(sample => (double)sample * sample));
    }

    [TestMethod]
    public void WhoIsHeardShowsWhileTheyAreHeard()
    {
        using var client = new Listener(Plain);
        Assert.IsNull(client.Context.Heard);
        client.Receive(3);
        client.Listen(12, 480);
        Assert.AreEqual((Sender, false), client.Context.Heard);
        client.Listen(2, 480);
        Assert.IsNull(client.Context.Heard, "it is over");
    }

    [TestMethod]
    public void WhatCannotBeDecryptedIsNoiseFromNobody()
    {
        using var client = new Listener(Plain);
        client.Receive(3, decryptable: false);
        Assert.IsGreaterThan(0.01, Loudness(client.Listen(3)));
        Assert.IsNull(client.Context.Heard);
    }

    [TestMethod]
    public void TalkingHasTones()
    {
        using var client = new Listener(Plain with { RadioTxStartEffect = true, RadioTxEndEffect = true });
        Assert.AreEqual(0, Loudness(client.Listen(5)));
        client.Context.Tuned = client.Context.Tuned with { Sending = true };
        Assert.IsGreaterThan(0.001, Loudness(client.Listen(20)), "at the start");
        Assert.AreEqual(0, Loudness(client.Listen(5)));
        client.Context.Tuned = client.Context.Tuned with { Sending = false };
        Assert.IsGreaterThan(0.001, Loudness(client.Listen(20)), "at the end");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheNoiseOfRadiosCanBeTurnedOff(bool noise)
    {
        using var client = new Listener(Plain with { RadioBackgroundNoise = noise });
        client.Receive(10, level: 0);
        Assert.AreEqual(noise, Loudness(client.Listen(10)) > 0.0001);
    }

    private sealed class Listener : IDisposable
    {
        private readonly VoiceEncoder _encoder = new();
        private readonly RadioMixingProvider _radio;
        private readonly ClientAudioProvider _voice;

        public Listener(RadioEffectOptions profile, bool agc = false)
        {
            Context = new TestAudioContext(profile) { Voices = new ReceivedVoiceOptions { IncomingAudioAGC = agc } };
            Recording = new AudioRecordingManager(Context);
            _radio = new RadioMixingProvider(Radio, Context, Recording);
            _voice = new ClientAudioProvider(Context, _ => _radio);
        }

        public TestAudioContext Context { get; }
        public AudioRecordingManager Recording { get; }

        public void Dispose()
        {
            _encoder.Dispose();
            _voice.Dispose();
        }

        /// <summary>Packets of 40 ms, as the microphone sends them.</summary>
        public void Receive(int packets, Modulation modulation = Modulation.AM, int first = 0, bool lost = false,
            int radio = Radio, bool decryptable = true, float level = 0.2f)
        {
            var frame = new float[Constants.MIC_SEGMENT_FRAMES];
            for (var packet = first; packet < first + packets; packet++)
            {
                for (var i = 0; i < frame.Length; i++)
                    frame[i] = (float)(level * Math.Sin(2 * Math.PI * 440 * (packet * frame.Length + i) /
                                                        Constants.MIC_SAMPLE_RATE));
                var encoded = _encoder.Encode(frame);
                if (lost) continue;
                _voice.AddClientAudioSamples(new ClientAudio
                {
                    EncodedAudio = encoded, ClientGuid = Sender, OriginalClientGuid = Sender,
                    PacketNumber = (ulong)packet + 1, Ambient = new Ambient(),
                    Receivers =
                    [
                        new ClientAudioReceiver
                        {
                            ReceivedRadio = radio, Frequency = 251e6, Modulation = modulation, Volume = 1,
                            Decryptable = decryptable
                        }
                    ]
                });
            }
        }

        /// <summary>As the microphone does it with our own voice: a packet goes in, and one comes out.</summary>
        public float[] TalkAndRead(int packet, int radio)
        {
            Receive(1, first: packet, radio: radio);
            return Listen(1);
        }

        public float[] Listen(int buffers, int frames = 0)
        {
            if (frames == 0) frames = Constants.OUTPUT_SEGMENT_FRAMES;
            var time = TimeSpan.FromSeconds(frames / 48000.0);
            var heard = new List<float>();
            var buffer = new float[frames];
            for (var i = 0; i < buffers; i++)
            {
                _voice.Tick(time);
                _radio.EndTick();
                _radio.Read(buffer);
                heard.AddRange(buffer);
            }

            return heard.ToArray();
        }
    }
}
