using System;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio;

/// <summary>Speex holds back one frame of sound, so how it is used decides about delay.</summary>
[TestClass]
public class NoiseSuppressionTests
{
    [TestMethod]
    [DataRow(true, 10)]
    [DataRow(false, 0)]
    public void TheMicrophoneIsDelayedBy(bool denoise, int milliseconds)
    {
        var context = new TestAudioContext(new ProfileSettings());
        context.Settings.Update(s => s with { Denoise = denoise });
        using var speex = new SpeexProcessor(context.Settings, 16000);

        var sound = Tones(16000);
        var processed = sound.Select(s => (short)(s * 32767)).ToArray();
        for (var at = 0; at < processed.Length; at += Constants.MIC_SEGMENT_FRAMES)
            speex.Process(new ArraySegment<short>(processed, at, Constants.MIC_SEGMENT_FRAMES));
        Assert.AreEqual(milliseconds, Delay(sound, processed.Select(s => s / 32767f).ToArray(), 16000), 0.5);
    }

    [TestMethod]
    [DataRow(true, true, 10)]
    [DataRow(true, false, 10)]
    [DataRow(false, true, 10)]
    [DataRow(false, false, 0)]
    public void AReceivedVoiceIsDelayedBy(bool denoise, bool agc, int milliseconds)
    {
        var speex = new SpeexPreprocessorProvider();
        var sound = Tones(48000);
        var processed = sound.ToArray();
        for (var at = 0; at < processed.Length; at += Constants.OUTPUT_SEGMENT_FRAMES)
            speex.Process(processed.AsSpan(at, Constants.OUTPUT_SEGMENT_FRAMES),
                new ClientSettings { IncomingAudioDenoise = denoise, IncomingAudioAgc = agc });
        Assert.AreEqual(milliseconds, Delay(sound, processed, 48000), 0.5);
    }

    /// <summary>Two seconds of bursts that are as irregular as speech.</summary>
    private static float[] Tones(int rate)
    {
        return Enumerable.Range(0, rate * 2).Select(i =>
        {
            var t = i / (double)rate;
            var syllable = Math.Max(0, Math.Sin(2 * Math.PI * 3 * t) * Math.Sin(2 * Math.PI * 1.7 * t));
            return (float)(0.4 * syllable * Math.Sin(2 * Math.PI * (300 + 200 * t) * t));
        }).ToArray();
    }

    private static double Delay(float[] sound, float[] processed, int rate)
    {
        var longest = rate / 20;
        return Enumerable.Range(0, longest)
                .MaxBy(d => Enumerable.Range(0, sound.Length - longest).Sum(i => (double)sound[i] * processed[i + d])) *
            1000.0 / rate;
    }
}