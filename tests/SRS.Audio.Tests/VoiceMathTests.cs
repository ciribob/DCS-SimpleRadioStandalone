using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.Dsp;
using SRS.Audio.Receiving;

namespace SRS.Audio.Tests;

[TestClass]
public class VoiceMathTests
{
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
