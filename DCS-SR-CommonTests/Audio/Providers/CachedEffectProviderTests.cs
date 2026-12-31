using System;
using System.IO;
using System.Linq;
using System.Text;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Providers;

[TestClass]
public class CachedEffectProviderTests
{
    [TestMethod]
    public void Seek_WrapsOffsetAndReadsFromRequestedPosition()
    {
        var samples = Enumerable.Range(0, 10).Select(i => (short)(i * 1000)).ToArray();
        var wav = BuildPcm16Wav(samples, Constants.OUTPUT_SAMPLE_RATE);
        var effect = new CachedAudioEffect(
            CachedAudioEffect.AudioEffectTypes.AMBIENT_COCKPIT,
            "test.wav",
            "unused",
            _ => new MemoryStream(wav));
        Assert.IsTrue(effect.Loaded);

        var provider = new CachedEffectProvider { Effect = effect };
        provider.Seek(13); // 13 % 10 == 3

        var buffer = new float[12];
        Assert.AreEqual(buffer.Length, provider.Read(buffer));
        for (var i = 0; i < buffer.Length; i++)
            Assert.AreEqual(samples[(3 + i) % samples.Length] / 32768f, buffer[i], 1e-6f);
    }

    private static byte[] BuildPcm16Wav(short[] samples, int sampleRate)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);

        var dataSize = samples.Length * sizeof(short);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);
        foreach (var sample in samples)
            writer.Write(sample);

        writer.Flush();
        return stream.ToArray();
    }
}
