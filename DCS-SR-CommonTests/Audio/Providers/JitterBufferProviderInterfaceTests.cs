using System;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Providers;

[TestClass]
public class JitterBufferProviderInterfaceTests
{
    private static readonly TimeSpan FrameDuration = Constants.OutputAudioDuration;
    private const int FrameSamples = Constants.OUTPUT_SEGMENT_FRAMES;

    [TestMethod]
    public void Read_WhenEmpty_ReturnsNoSamples()
    {
        using var provider = new JitterBufferProviderInterface(Constants.OutputWaveFormat);

        using var frame = provider.Read(FrameDuration);

        Assert.AreEqual(0, frame.Voice.Length);
    }

    [TestMethod]
    public void Read_ReordersPacketsBySequenceNumber()
    {
        var firstGuid = Guid.NewGuid();
        var secondGuid = Guid.NewGuid();
        var encoded = EncodeFrame();

        using var provider = new JitterBufferProviderInterface(Constants.OutputWaveFormat);
        provider.AddSamples(CreateAudio(2, secondGuid, encoded));
        provider.AddSamples(CreateAudio(1, firstGuid, encoded));

        using var first = provider.Read(FrameDuration);
        using var second = provider.Read(FrameDuration);

        Assert.AreEqual(FrameSamples, first.Voice.Length);
        Assert.AreEqual(FrameSamples, second.Voice.Length);
        Assert.AreEqual(firstGuid, first.Descriptor.Guid);
        Assert.AreEqual(secondGuid, second.Descriptor.Guid);
    }

    [TestMethod]
    public void Read_SplitsLargePacketAcrossSmallerReads()
    {
        var guid = Guid.NewGuid();
        var encoded = EncodeFrame();
        var chunkDuration = TimeSpan.FromMilliseconds(10);
        var chunkSamples = 480;

        using var provider = new JitterBufferProviderInterface(Constants.OutputWaveFormat);
        provider.AddSamples(CreateAudio(1, guid, encoded));

        var total = 0;
        for (var i = 0; i < 4; i++)
        {
            using var frame = provider.Read(chunkDuration);
            Assert.AreEqual(chunkSamples, frame.Voice.Length);
            Assert.AreEqual(guid, frame.Descriptor.Guid);
            total += frame.Voice.Length;
        }

        Assert.AreEqual(FrameSamples, total);

        using var starved = provider.Read(chunkDuration);
        Assert.AreEqual(0, starved.Voice.Length);
    }

    [TestMethod]
    public void Read_ConcealsMissingPacketAcrossSmallerReadsAndResumes()
    {
        var firstGuid = Guid.NewGuid();
        var thirdGuid = Guid.NewGuid();
        var encoded = EncodeFrame();
        var chunkDuration = TimeSpan.FromMilliseconds(10);
        var chunkSamples = 480;

        using var provider = new JitterBufferProviderInterface(Constants.OutputWaveFormat);
        provider.AddSamples(CreateAudio(1, firstGuid, encoded));
        provider.AddSamples(CreateAudio(3, thirdGuid, encoded));

        using var first = provider.Read(FrameDuration);
        Assert.AreEqual(FrameSamples, first.Voice.Length);
        Assert.AreEqual(firstGuid, first.Descriptor.Guid);

        for (var i = 0; i < 4; i++)
        {
            using var missing = provider.Read(chunkDuration);
            Assert.AreEqual(chunkSamples, missing.Voice.Length);
            Assert.AreEqual(firstGuid, missing.Descriptor.Guid);
        }

        for (var i = 0; i < 4; i++)
        {
            using var third = provider.Read(chunkDuration);
            Assert.AreEqual(chunkSamples, third.Voice.Length);
            Assert.AreEqual(thirdGuid, third.Descriptor.Guid);
        }
    }

    // Most sound devices ask for 10 ms at a time, a quarter of a packet.
    [TestMethod]
    [DataRow(10)]
    [DataRow(40)]
    public void Read_ALostPacketOnlyCostsItself(int readMs)
    {
        var encoded = EncodeFrame();
        using var provider = new JitterBufferProviderInterface(Constants.OutputWaveFormat);
        var packet = 0;
        var silent = 0;
        for (var time = 0; time < 2000; time += readMs)
        {
            // One packet every 40 ms, as on a live call: nothing is waiting when number 20 is missing.
            if (time % 40 == 0 && ++packet != 20) provider.AddSamples(CreateAudio((ulong)packet, Guid.NewGuid(), encoded));

            using var frame = provider.Read(TimeSpan.FromMilliseconds(readMs));
            if (frame.Voice.Length == 0 || frame.Voice.Span.ToArray().Max(Math.Abs) < 0.005f) silent += readMs;
        }

        Assert.IsLessThanOrEqualTo(40, silent);
    }

    // One call, whose last packet has a number that is 250 too high: nothing is filled in up to there.
    [TestMethod]
    [DataRow(10)]
    [DataRow(40)]
    public void Read_OneWrongPacketNumberDoesNotKeepTheRadioBusy(int readMs)
    {
        using var provider = new JitterBufferProviderInterface(Constants.OutputWaveFormat);
        ulong packet = 0;
        var played = 0;
        for (var time = 0; time < 20_000; time += readMs)
        {
            if (time % 40 == 0 && packet < 25)
            {
                packet++;
                provider.AddSamples(CreateAudio(packet == 25 ? 25 + 250 : packet, Guid.NewGuid(), EncodeFrame()));
            }

            using var frame = provider.Read(TimeSpan.FromMilliseconds(readMs));
            played += frame.Voice.Length;
        }

        // 25 packets of 40 ms
        Assert.AreEqual(1000, played / 48, "ms of sound");
    }

    // Other programs may send packets of 20 ms. What is made up for one must not reach into the next.
    [TestMethod]
    public void Read_ConcealsNoMoreThanWhatIsMissing()
    {
        var third = Guid.NewGuid();
        var encoded = EncodeFrame(16_000, 320);
        using var provider = new JitterBufferProviderInterface(Constants.OutputWaveFormat);
        provider.AddSamples(CreateAudio(1, Guid.NewGuid(), encoded));
        provider.AddSamples(CreateAudio(3, third, encoded));

        for (var time = 0; time < 40; time += 10) provider.Read(TimeSpan.FromMilliseconds(10)).Dispose();

        using var frame = provider.Read(TimeSpan.FromMilliseconds(10));
        Assert.AreEqual(third, frame.Descriptor.Guid);
        Assert.AreEqual(480, frame.Voice.Length);
    }

    [TestMethod]
    public void Read_DecodesMultiFrameOpusPacket()
    {
        var guid = Guid.NewGuid();
        // At 48 kHz, a 40 ms encode is emitted as two 20 ms frames in one packet.
        var encoded = EncodeFrame(Constants.OUTPUT_SAMPLE_RATE, FrameSamples);

        using var provider = new JitterBufferProviderInterface(Constants.OutputWaveFormat);
        provider.AddSamples(CreateAudio(1, guid, encoded));

        using var frame = provider.Read(FrameDuration);

        Assert.AreEqual(FrameSamples, frame.Voice.Length);
        Assert.AreEqual(guid, frame.Descriptor.Guid);
    }

    [TestMethod]
    public void Read_ConcealsMissingPacketAndResumesWithNextPacket()
    {
        var firstGuid = Guid.NewGuid();
        var thirdGuid = Guid.NewGuid();
        var encoded = EncodeFrame();

        using var provider = new JitterBufferProviderInterface(Constants.OutputWaveFormat);
        provider.AddSamples(CreateAudio(1, firstGuid, encoded));
        provider.AddSamples(CreateAudio(3, thirdGuid, encoded));

        using var first = provider.Read(FrameDuration);
        using var missing = provider.Read(FrameDuration);
        using var third = provider.Read(FrameDuration);

        Assert.AreEqual(FrameSamples, first.Voice.Length);
        Assert.AreEqual(firstGuid, first.Descriptor.Guid);

        Assert.AreEqual(FrameSamples, missing.Voice.Length);
        // Concealment keeps the previous descriptor for continuity.
        Assert.AreEqual(firstGuid, missing.Descriptor.Guid);

        Assert.AreEqual(FrameSamples, third.Voice.Length);
        Assert.AreEqual(thirdGuid, third.Descriptor.Guid);
    }

    [TestMethod]
    public void Read_ConcealsLongMissingSpanWithZeroedTail()
    {
        var firstGuid = Guid.NewGuid();
        var fourthGuid = Guid.NewGuid();
        var encoded = EncodeFrame();

        using var provider = new JitterBufferProviderInterface(Constants.OutputWaveFormat);
        provider.AddSamples(CreateAudio(1, firstGuid, encoded));
        provider.AddSamples(CreateAudio(4, fourthGuid, encoded));

        using var first = provider.Read(FrameDuration);
        Assert.AreEqual(FrameSamples, first.Voice.Length);
        Assert.AreEqual(firstGuid, first.Descriptor.Guid);

        // Missing 80 ms: decode the largest valid Opus concealment frame (60 ms),
        // then zero-fill the remaining 20 ms.
        using var missing = provider.Read(Constants.OutputAudioDuration * 2);
        var missingSamples = 2 * FrameSamples;
        var plcSamples = (int)TimeSpan.FromMilliseconds(60).TotalSamples(Constants.OUTPUT_SAMPLE_RATE);

        Assert.AreEqual(missingSamples, missing.Voice.Length);
        Assert.IsFalse(missing.Voice.Span.Slice(plcSamples).ToArray().Any(sample => sample != 0f));

        using var fourth = provider.Read(FrameDuration);
        Assert.AreEqual(FrameSamples, fourth.Voice.Length);
        Assert.AreEqual(fourthGuid, fourth.Descriptor.Guid);
    }

    private static byte[] EncodeFrame()
    {
        return EncodeFrame(Constants.MIC_SAMPLE_RATE, Constants.MIC_SEGMENT_FRAMES);
    }

    private static byte[] EncodeFrame(int sampleRate, int sampleCount)
    {
        using var encoder = OpusEncoder.Create(sampleRate, 1, Application.Voip);
        var pcm = new float[sampleCount];
        for (var i = 0; i < pcm.Length; i++)
        {
            pcm[i] = 0.1f * MathF.Sin(2 * MathF.PI * 440 * i / sampleRate);
        }

        var encoded = new byte[4000];
        var length = encoder.Encode(pcm, encoded);
        return encoded.AsSpan(0, length).ToArray();
    }

    private static ClientAudio CreateAudio(ulong packetNumber, Guid clientGuid, byte[] encoded)
    {
        return new ClientAudio
        {
            EncodedAudio = encoded,
            PacketNumber = packetNumber,
            ClientGuid = clientGuid,
            OriginalClientGuid = clientGuid,
            Receivers = Array.Empty<ClientAudioReceiver>()
        };
    }
}
