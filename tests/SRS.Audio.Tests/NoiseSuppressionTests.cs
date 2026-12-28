using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Effects;
using NAudio.Wave;
using SRS.Audio.Mixing;
using SRS.Audio.Receiving;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Tests.Support;

namespace SRS.Audio.Tests;

/// <summary>What cleans up a voice needs to hear some of it first.</summary>
[TestClass]
public class NoiseSuppressionTests
{
    [TestMethod]
    public void TheMicrophoneIsDelayed()
    {
        var denoiser = new NoiseSuppressionEffect();
        denoiser.Configure(WaveFormat.CreateIeeeFloatWaveFormat(16000, 1));
        Assert.AreEqual(32, Through(denoiser, 16000, Constants.MIC_SEGMENT_FRAMES), 0.5);
    }

    [TestMethod]
    public void AReceivedVoiceIsHardlyDelayed()
    {
        var context = new TestAudioContext(new RadioEffectOptions { EffectsRatio = 0, RadioBackgroundNoise = false });
        var pipeline = new ClientTransmissionPipelineProvider(context);
        var sound = Tones(48000);
        var processed = new List<float>();
        foreach (var part in sound.Chunk(480))
        {
            var audio = new PooledArray<float>(part.Length);
            part.CopyTo(audio.Span);
            using var frame = new TransmissionFrame
                { Audio = audio, Receiver = new ClientAudioReceiver { Modulation = Modulation.AM } };
            pipeline.Process(frame);
            processed.AddRange(audio.Span);
        }

        Assert.AreEqual(1, Delay(sound, processed.ToArray(), 48000), 0.5, "the limiter looks 1 ms ahead");
    }

    private static double Through(AudioEffect effect, int rate, int length)
    {
        var sound = Tones(rate);
        var processed = sound.ToArray();
        for (var at = 0; at < processed.Length; at += length) effect.Process(processed.AsSpan(at, length));
        return Delay(sound, processed, rate);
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