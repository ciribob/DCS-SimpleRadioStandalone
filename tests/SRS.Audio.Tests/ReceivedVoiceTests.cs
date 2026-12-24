using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;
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
        { EffectsRatio = 0, RadioRxStartEffect = false, RadioRxEndEffect = false };

    [TestMethod]
    public void AVoiceIsHeardOnBothSidesForAsLongAsItLasts()
    {
        using var client = new Listener(Plain);
        client.Receive(25); // one second

        var (left, right) = client.Listen(40);
        var expected = 0.1 / Math.Sqrt(2); // half of it on each side
        Assert.AreEqual(expected, Loudness(left.Skip(4800).Take(33600)), 0.015, "left");
        Assert.AreEqual(expected, Loudness(right.Skip(4800).Take(33600)), 0.015, "right");
        Assert.AreEqual(1.0, left.Count(sample => Math.Abs(sample) > 0.001) / 48000.0, 0.1, "seconds");
    }

    [TestMethod]
    public void EachClientInAProgramHasItsOwnSettings()
    {
        using var left = new Listener(Plain with { Balances = [0, -1] });
        using var right = new Listener(Plain with { Balances = [0, 1] });
        left.Receive(10);
        right.Receive(10);

        var heardByLeft = left.Listen(10);
        var heardByRight = right.Listen(10);
        Assert.IsTrue(Loudness(heardByLeft.Left) > 0.05 && Loudness(heardByLeft.Right) < 0.001);
        Assert.IsTrue(Loudness(heardByRight.Right) > 0.05 && Loudness(heardByRight.Left) < 0.001);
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

    private static double SecondsHeard(RadioEffectOptions profile, Modulation modulation)
    {
        using var client = new Listener(profile);
        client.Receive(5, modulation);
        return client.Listen(40).Left.Count(sample => Math.Abs(sample) > 0.0005) / 48000.0;
    }

    [TestMethod]
    [DataRow("mp3")]
    [DataRow("opus")]
    public void AVoiceIsRecorded(string format)
    {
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
    [DataRow("opus")]
    public void TheLastWordsAreRecorded(string format) // was known bug #164
    {
        var before = Recordings(format);
        using var client = new Listener(Plain);
        client.Context.Recording = new RecordingOptions
        {
            RecordAudio = true, RecordingFormat = format, SingleFileMixdown = true
        };

        client.Recording.Start("me");
        var tone = Enumerable.Range(0, 48000).Select(i => (float)Math.Sin(i * 0.05) * 0.3f).ToArray();
        client.Recording.AppendPlayerAudio(tone, 4800, Radio);
        Thread.Sleep(700); // it looks for audio twice a second
        client.Recording.AppendPlayerAudio(tone, tone.Length, Radio);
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
            RecordAudio = true, RecordingFormat = "mp3", RecordingQuality = "not one of LAME"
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

        var expected = usual.Listen(90, 480).Left;
        var actual = odd.Listen(97, 441).Left;
        var difference = Enumerable.Range(0, 42000).Max(i => Math.Abs(expected[i] - actual[i]));
        Assert.IsLessThan(0.001f, difference);
    }

    [TestMethod]
    public void OurOwnVoiceIsNotLateAfterTalkingOnAnotherRadio() // was known bug #127
    {
        using var client = new Listener(Plain, own: true);
        for (var packet = 0; packet < 40; packet++)
        {
            var other = packet is >= 20 and < 23;
            var played = client.TalkAndRead(packet, other ? 2 : Radio);
            if (packet > 2) Assert.IsGreaterThan(0.05, played.Length == 0 ? 0 : Loudness(played), $"packet {packet}");
        }
    }

    [TestMethod]
    public void ALostPacketIsNotTheEndOfATransmission() // was known bug #87
    {
        // the tone would play in the middle
        var without = Talk(Plain);
        var with = Talk(Plain with { RadioRxEndEffect = true });
        CollectionAssert.AreEqual(without, with);
        return;

        List<float> Talk(RadioEffectOptions profile)
        {
            using var client = new Listener(profile);
            var heard = new List<float>();
            for (var packet = 0; packet < 60; packet++)
            {
                client.Receive(1, first: packet, lost: packet % 25 == 24);
                heard.AddRange(client.Listen(4, 480).Left);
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

    private sealed class Listener : IDisposable
    {
        private readonly OpusEncoder _encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
        private readonly RadioMixingProvider _radio;
        private readonly ClientAudioProvider _voice;

        public Listener(RadioEffectOptions profile, bool clean = false, bool own = false)
        {
            Context = new TestAudioContext(profile);
            Context.Voices = new ReceivedVoiceOptions { IncomingAudioAGC = clean, IncomingAudioDenoise = clean };
            Recording = new AudioRecordingManager(Context);
            _voice = new ClientAudioProvider(Context, own);
            _radio = new RadioMixingProvider(WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 2),
                Radio, Context, Recording);
            _radio.AddMixerInput(_voice);
        }

        public TestAudioContext Context { get; }
        public AudioRecordingManager Recording { get; }

        public void Dispose()
        {
            _encoder.Dispose();
        }

        /// <summary>Packets of 40 ms, as the microphone sends them.</summary>
        public void Receive(int packets, Modulation modulation = Modulation.AM, int first = 0, bool lost = false,
            int radio = Radio)
        {
            for (var packet = first; packet < first + packets; packet++)
            {
                var pcm = new byte[Constants.MIC_SEGMENT_FRAMES * 2];
                for (var i = 0; i < Constants.MIC_SEGMENT_FRAMES; i++)
                {
                    var t = (double)(packet * Constants.MIC_SEGMENT_FRAMES + i) / Constants.MIC_SAMPLE_RATE;
                    BitConverter.TryWriteBytes(pcm.AsSpan(i * 2),
                        (short)(0.2 * short.MaxValue * Math.Sin(2 * Math.PI * 440 * t)));
                }

                var encoded = _encoder.Encode(pcm, pcm.Length, out var length);
                if (lost) continue;
                _voice.AddClientAudioSamples(new ClientAudio
                {
                    EncodedAudio = encoded.AsSpan(0, length).ToArray(), ClientGuid = Sender,
                    OriginalClientGuid = Sender,
                    ReceivedRadio = radio, Frequency = 251e6, Modulation = (short)modulation, Volume = 1,
                    Decryptable = true, PacketNumber = (ulong)packet + 1, Ambient = new Ambient()
                });
            }
        }

        /// <summary>As the microphone does it with our own voice: a packet goes in, and one comes out.</summary>
        public float[] TalkAndRead(int packet, int radio)
        {
            Receive(1, first: packet, radio: radio);
            return _voice.Read(radio, Constants.OUTPUT_SEGMENT_FRAMES)?.Audio ?? [];
        }

        public (float[] Left, float[] Right) Listen(int buffers, int frames = 0)
        {
            if (frames == 0) frames = Constants.OUTPUT_SEGMENT_FRAMES;
            var heard = new List<float>();
            for (var i = 0; i < buffers; i++)
            {
                var buffer = new float[frames * 2];
                _radio.Read(buffer, 0, buffer.Length);
                heard.AddRange(buffer);
            }

            return (heard.Where((_, i) => i % 2 == 0).ToArray(), heard.Where((_, i) => i % 2 == 1).ToArray());
        }
    }
}