using System;
using System.Linq;
using System.Numerics;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio;

[TestClass]
public class VoiceMathTests
{
    [TestMethod]
    [DataRow(0.5, 0f, 1f)]
    [DataRow(0.85, 0f, 1f)]
    [DataRow(0.9, 0f, 0.01f)]
    [DataRow(1.0, 0f, 0f)]
    [DataRow(0.5, 0.25f, 0.5625f)]
    [DataRow(0.9, 0.5f, 0.0025f)]
    public void LossesReduceTheVolume(double receivingPower, float lineOfSightLoss, float expected)
    {
        Assert.AreEqual(expected, VoiceMath.VolumeAfterLoss(receivingPower, lineOfSightLoss), 0.0001f);
    }

    /// <summary>Weak signals have to sound as they do in 2.4.1.0 until we decide otherwise (known bug #42).</summary>
    [TestMethod]
    public void WeakSignalsAreAsLoudAsIn2410()
    {
        for (var power = 0.0; power <= 1.0; power += 0.01)
        for (var terrain = 0f; terrain < 1f; terrain += 0.05f)
        {
            var released = Enumerable.Repeat(0.8f, 1920).ToArray();
            var now = released.ToArray();

            LossIn2410(power, terrain, released);
            VoiceMath.Multiply(now, VoiceMath.VolumeAfterLoss(power, terrain));

            for (var i = 0; i < now.Length; i++)
                Assert.AreEqual(released[i], now[i], 0.000001f, $"range {power:0.00}, terrain {terrain:0.00}, sample {i}");
        }
    }

    /// <summary>ClientAudioProvider.AdjustVolumeForLoss as released, with its second loop starting too early.</summary>
    private static void LossIn2410(double receivingPower, float lineOfSightLoss, float[] audio)
    {
        var vectorSize = Vector<float>.Count;
        var remainder = audio.Length % vectorSize;
        var power = receivingPower > 0.85 ? 1f - (float)receivingPower : 1f;
        var terrain = lineOfSightLoss > 0 ? 1f - lineOfSightLoss : 1f;

        for (var i = 0; i < audio.Length - remainder; i++) audio[i] = audio[i] * power * terrain;
        for (var i = remainder; i < audio.Length; i++) audio[i] = audio[i] * power * terrain;
    }

    [TestMethod]
    [DataRow(1920)] // 40 ms
    [DataRow(1923)]
    [DataRow(3)]
    [DataRow(0)]
    public void EverySampleIsMultipliedOnce(int length)
    {
        var audio = Enumerable.Repeat(0.8f, length).ToArray();
        VoiceMath.Multiply(audio, 0.5f);
        Assert.IsTrue(audio.All(sample => Math.Abs(sample - 0.4f) < 0.0001f));
    }

    [TestMethod]
    [DataRow(5)] // shorter than a vector
    [DataRow(16)]
    [DataRow(1003)] // was known bug #43: read past the end of a sound like this
    public void ALoopContinuesWhereItWas(int length)
    {
        var loop = Enumerable.Range(1, length).Select(i => i / 2000f).ToArray();
        var audio = new float[4000];

        var position = 0;
        for (var start = 0; start < audio.Length; start += 333)
            position = VoiceMath.MixLoop(audio.AsSpan(start, Math.Min(333, audio.Length - start)), loop, 0.5f, position);

        for (var i = 0; i < audio.Length; i++) Assert.AreEqual(loop[i % length] / 2, audio[i], 0.00001f, $"sample {i}");
        Assert.AreEqual(audio.Length % length, position);
    }

    [TestMethod]
    public void SamplesThatWouldClipAreLeftAlone()
    {
        var audio = Enumerable.Range(0, 21).Select(i => i % 2 == 0 ? 0.9f : -0.9f).ToArray();
        VoiceMath.MixLoop(audio, new[] { 0.5f }, 1, 0);
        for (var i = 0; i < audio.Length; i++) Assert.AreEqual(i % 2 == 0 ? 0.9f : -0.4f, audio[i], 0.0001f);
    }
}
