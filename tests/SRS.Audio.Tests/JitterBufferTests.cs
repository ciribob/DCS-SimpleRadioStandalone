using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.Receiving;
using SRS.Audio.ThirdParty.Opus;
using SRS.Audio.ThirdParty.Opus.Core;
using SRS.Protocol;

namespace SRS.Audio.Tests;

/// <summary>Packets that are lost or broken, and players who leave. Master has the same tests.</summary>
[TestClass]
public class JitterBufferTests
{
    private static readonly int FrameSamples = Constants.OUTPUT_SEGMENT_FRAMES;

    [TestMethod]
    [DataRow(10)] // most sound devices ask for this much, a quarter of a packet
    [DataRow(40)]
    public void ALostPacketOnlyCostsItself(int readMs)
    {
        var encoded = Encode();
        using var buffer = new VoiceJitterBuffer();
        var packet = 0;
        var silent = 0;
        for (var time = 0; time < 2000; time += readMs)
        {
            if (time % 40 == 0 && ++packet != 20) buffer.AddSamples(Packet((ulong)packet, encoded));

            using var frame = buffer.Read(TimeSpan.FromMilliseconds(readMs));
            if (frame.Voice.Length == 0 || frame.Voice.Span.ToArray().Max(Math.Abs) < 0.005f) silent += readMs;
        }

        Assert.IsLessThanOrEqualTo(40, silent);
    }

    /// <summary>Other programs may send packets of 20 ms. What is made up for one must not reach into the next.</summary>
    [TestMethod]
    public void NoMoreIsMadeUpThanWhatIsMissing()
    {
        var encoded = Encode(Constants.MIC_SEGMENT_FRAMES / 2);
        var third = Guid.NewGuid();
        using var buffer = new VoiceJitterBuffer();
        buffer.AddSamples(Packet(1, encoded));
        buffer.AddSamples(new ClientAudio { EncodedAudio = encoded, PacketNumber = 3, ClientGuid = third, Receivers = [] });
        for (var time = 0; time < 40; time += 10) buffer.Read(TimeSpan.FromMilliseconds(10)).Dispose();

        using var frame = buffer.Read(TimeSpan.FromMilliseconds(10));
        Assert.AreEqual(third, frame.Descriptor.Guid);
        Assert.AreEqual(480, frame.Voice.Length);
    }

    /// <summary>Somebody who lets go of the key and presses it again. Nothing is lost on the way.</summary>
    [TestMethod]
    [DataRow(10, 120)]
    [DataRow(40, 120)]
    [DataRow(10, 520)]
    [DataRow(40, 520)]
    public void ACallSoonAfterTheLastOneIsComplete(int readMs, int pauseMs)
    {
        var encoded = Encode();
        using var buffer = new VoiceJitterBuffer();
        var played = 0;
        ulong packet = 0;
        for (var time = 0; time < 4000; time += readMs)
        {
            if (time % 40 == 0 && (time < 1000 || (time >= 1000 + pauseMs && time < 2000)))
                buffer.AddSamples(Packet(++packet, encoded));

            using var frame = buffer.Read(TimeSpan.FromMilliseconds(readMs));
            played += frame.Voice.Length;
        }

        Assert.AreEqual((int)packet * FrameSamples, played);
    }

    /// <summary>Without a lock this ends the whole test run with an access violation.</summary>
    [TestMethod]
    public void SomebodyCanLeaveWhileTheyAreDecoded()
    {
        var encoded = Encode();
        for (var i = 0; i < 1000; i++)
        {
            var buffer = new VoiceJitterBuffer();
            for (ulong packet = 1; packet < 10; packet++) buffer.AddSamples(Packet(packet, encoded));
            var reading = Task.Run(() =>
            {
                for (var read = 0; read < 40; read++) buffer.Read(TimeSpan.FromMilliseconds(10)).Dispose();
            });
            Thread.SpinWait(20 + i * 37 % 4000);
            buffer.Dispose();
            reading.Wait();
        }
    }

    [TestMethod]
    [DataRow(1ul, 1_000_000ul)]
    [DataRow(1_000_000ul, 1ul)]
    [DataRow(1ul, 200_000_000_000_000_000ul)] // close to the last time that fits in a long
    public void AJumpInThePacketNumbersIsNotFilledIn(ulong before, ulong after)
    {
        using var buffer = new VoiceJitterBuffer();
        foreach (var number in new[] { before, after })
        {
            buffer.AddSamples(Packet(number, Encode()));
            using var frame = buffer.Read(TimeSpan.FromMilliseconds(40));
            Assert.AreEqual(FrameSamples, frame.Voice.Length);
        }

        using var nothing = buffer.Read(TimeSpan.FromMilliseconds(40));
        Assert.AreEqual(0, nothing.Voice.Length);
    }

    /// <summary>The time of such a packet wraps to before the beginning. It isn't heard, but the next ones are.</summary>
    [TestMethod]
    public void ANumberTooLargeForATimeOnlyCostsItself()
    {
        using var buffer = new VoiceJitterBuffer();
        buffer.AddSamples(Packet(300_000_000_000_000_000, Encode()));
        buffer.Read(TimeSpan.FromMilliseconds(40)).Dispose();

        buffer.AddSamples(Packet(5, Encode()));
        using var frame = buffer.Read(TimeSpan.FromMilliseconds(40));
        Assert.AreEqual(FrameSamples, frame.Voice.Length);
    }

    [TestMethod]
    public void OneWrongNumberCostsNothingElse()
    {
        using var buffer = new VoiceJitterBuffer();
        var played = 0;
        for (ulong packet = 1; packet <= 20; packet++)
        {
            buffer.AddSamples(Packet(packet == 10 ? 1_000_000 : packet, Encode()));
            using var frame = buffer.Read(TimeSpan.FromMilliseconds(40));
            played += frame.Voice.Length;
        }

        Assert.AreEqual(20 * FrameSamples, played);
    }

    [TestMethod]
    public void AfterABrokenPacketTheNextOnePlays()
    {
        using var buffer = new VoiceJitterBuffer();
        buffer.AddSamples(Packet(1, [0x4B, 0xFF, 0xFF, 0xFF]));
        buffer.AddSamples(Packet(2, []));
        for (var i = 0; i < 20; i++) buffer.Read(TimeSpan.FromMilliseconds(10)).Dispose();

        buffer.AddSamples(Packet(3, Encode()));
        using var frame = buffer.Read(TimeSpan.FromMilliseconds(40));
        Assert.AreEqual(FrameSamples, frame.Voice.Length);
    }

    /// <summary>One sample less in every buffer of a sound device is a gap that repeats hundreds of times a second.</summary>
    [TestMethod]
    [DataRow(16_000)]
    [DataRow(44_100)]
    [DataRow(48_000)]
    public void SamplesSurviveBeingTurnedIntoTime(int sampleRate)
    {
        for (var samples = 0; samples < 10_000; samples++)
            Assert.AreEqual(samples, AudioTime.OfSamples(samples, sampleRate).TotalSamples(sampleRate));
    }

    private static byte[] Encode(int samples = 640)
    {
        using var encoder = OpusEncoder.Create(Constants.MIC_SAMPLE_RATE, 1, Application.Voip);
        var pcm = Enumerable.Range(0, samples)
            .Select(i => 0.1f * MathF.Sin(2 * MathF.PI * 440 * i / Constants.MIC_SAMPLE_RATE)).ToArray();
        var encoded = new byte[4000];
        return encoded[..encoder.Encode(pcm, encoded)];
    }

    private static ClientAudio Packet(ulong number, byte[] encoded)
    {
        return new ClientAudio { EncodedAudio = encoded, PacketNumber = number, Receivers = [] };
    }
}
