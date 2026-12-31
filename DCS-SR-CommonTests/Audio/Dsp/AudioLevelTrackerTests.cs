using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Dsp;

[TestClass]
public class AudioLevelTrackerTests
{
    private const float Amplitude = 0.1f;
    private const float Frequency = 440f;
    private const int DefaultSampleRate = 48000;

    [TestMethod]
    public void Process_ConstantSine_ConvergesToExpectedRms()
    {
        var tracker = new AudioLevelTracker(DefaultSampleRate, useVoiceActivity: true);
        var samples = GenerateTone(DefaultSampleRate, 2.0, Amplitude);

        ProcessInChunks(tracker, samples, DefaultSampleRate / 25);

        var expectedRms = Amplitude / MathF.Sqrt(2f);
        Assert.AreEqual(expectedRms, tracker.RmsLinear, 0.01f);
    }

    [TestMethod]
    public void Process_IsIndependentOfBlockSize()
    {
        var samples = GenerateTone(DefaultSampleRate, 2.0, Amplitude);
        var wholeBlocks = new AudioLevelTracker(DefaultSampleRate, useVoiceActivity: true);
        var oddBlocks = new AudioLevelTracker(DefaultSampleRate, useVoiceActivity: true);

        ProcessInChunks(wholeBlocks, samples, DefaultSampleRate / 25);

        var position = 0;
        var sizes = new[] { 1, 7, 257, 1000, 4000 };
        var sizeIndex = 0;
        while (position < samples.Length)
        {
            var count = Math.Min(sizes[sizeIndex % sizes.Length], samples.Length - position);
            oddBlocks.Process(samples.AsSpan(position, count));
            position += count;
            sizeIndex++;
        }

        Assert.AreEqual(wholeBlocks.RmsLinear, oddBlocks.RmsLinear, 1e-6f);
    }

    [TestMethod]
    public void Process_IsConsistentAcrossSampleRates()
    {
        const int lowSampleRate = 16000;
        var fullRate = new AudioLevelTracker(DefaultSampleRate, useVoiceActivity: true);
        var lowRate = new AudioLevelTracker(lowSampleRate, useVoiceActivity: true);

        ProcessInChunks(fullRate, GenerateTone(DefaultSampleRate, 2.0, Amplitude), DefaultSampleRate / 25);
        ProcessInChunks(lowRate, GenerateTone(lowSampleRate, 2.0, Amplitude), lowSampleRate / 25);

        Assert.AreEqual(fullRate.RmsDb, lowRate.RmsDb, 0.1f);
    }

    [TestMethod]
    public void Process_RisesQuicklyWhenSpeechStarts()
    {
        var tracker = new AudioLevelTracker(DefaultSampleRate, useVoiceActivity: true);
        var samples = GenerateTone(DefaultSampleRate, 0.1, Amplitude);

        tracker.Process(samples);

        var expectedRms = Amplitude / MathF.Sqrt(2f);
        Assert.IsTrue(tracker.RmsLinear > expectedRms * 0.8f,
            $"Speech level took too long to rise: {tracker.RmsLinear} vs {expectedRms}");
    }

    [TestMethod]
    public void Process_HoldsReferenceDuringPause()
    {
        var tracker = new AudioLevelTracker(DefaultSampleRate, useVoiceActivity: true);
        var speech = GenerateTone(DefaultSampleRate, 1.0, Amplitude);
        var pauseSamples = DefaultSampleRate / 5;
        var longSilence = new float[DefaultSampleRate * 4];

        tracker.Process(speech);
        var speechLevel = tracker.RmsLinear;
        Assert.IsTrue(speechLevel > 0.05f);

        tracker.Process(new float[pauseSamples]);
        Assert.IsTrue(tracker.RmsLinear > speechLevel * 0.7f,
            $"Level fell too far during a short pause: {tracker.RmsLinear} vs {speechLevel}");

        tracker.Process(longSilence);
        Assert.IsTrue(tracker.RmsLinear > speechLevel * 0.7f,
            $"Reference should hold through silence: {tracker.RmsLinear} vs {speechLevel}");
    }

    [TestMethod]
    public void Process_IgnoresBelowMinimumLevel()
    {
        var tracker = new AudioLevelTracker(DefaultSampleRate, useVoiceActivity: true, minLevelDb: -40f);
        var quiet = GenerateTone(DefaultSampleRate, 1.0, 0.001f);

        tracker.Process(quiet);

        Assert.AreEqual(0f, tracker.RmsLinear);
        Assert.AreEqual(-40f, tracker.RmsDb);
    }

    [TestMethod]
    public void Process_WithLowFloor_TracksQuietVoice()
    {
        var quiet = GenerateTone(DefaultSampleRate, 1.0, 0.001f);
        var defaultTracker = new AudioLevelTracker(DefaultSampleRate, useVoiceActivity: true);
        var lowFloorTracker = new AudioLevelTracker(DefaultSampleRate, useVoiceActivity: true, minLevelDb: -90f);

        defaultTracker.Process(quiet);
        lowFloorTracker.Process(quiet);

        Assert.IsFalse(defaultTracker.HasLevel);
        Assert.AreEqual(0f, defaultTracker.RmsLinear);

        var expectedRmsDb = 20f * MathF.Log10(0.001f / MathF.Sqrt(2f));
        Assert.IsTrue(lowFloorTracker.HasLevel);
        Assert.AreEqual(expectedRmsDb, lowFloorTracker.RmsDb, 0.5f);
    }

    [TestMethod]
    public void Reset_ClearsTrackedLevel()
    {
        var tracker = new AudioLevelTracker(DefaultSampleRate, useVoiceActivity: true);
        tracker.Process(GenerateTone(DefaultSampleRate, 1.0, Amplitude));
        Assert.IsTrue(tracker.RmsLinear > 0f);

        tracker.Reset();

        Assert.AreEqual(0f, tracker.RmsLinear);
        Assert.AreEqual(-60f, tracker.RmsDb);
    }

    [TestMethod]
    public void Process_WithoutVoiceActivity_TracksSignalAndSetsHasLevel()
    {
        var tracker = new AudioLevelTracker(DefaultSampleRate);
        Assert.IsFalse(tracker.HasLevel);

        var samples = GenerateTone(DefaultSampleRate, 0.5, Amplitude);
        ProcessInChunks(tracker, samples, DefaultSampleRate / 25);

        var expectedRms = Amplitude / MathF.Sqrt(2f);
        Assert.IsTrue(tracker.HasLevel);
        Assert.AreEqual(expectedRms, tracker.RmsLinear, 0.01f);
    }

    [TestMethod]
    public void Process_WithoutVoiceActivity_HoldsLevelThroughSilence()
    {
        var tracker = new AudioLevelTracker(DefaultSampleRate);
        ProcessInChunks(tracker, GenerateTone(DefaultSampleRate, 1.0, Amplitude), DefaultSampleRate / 25);
        var signalLevel = tracker.RmsLinear;
        Assert.IsTrue(signalLevel > 0f);

        tracker.Process(new float[DefaultSampleRate * 4]);

        Assert.IsTrue(tracker.RmsLinear > signalLevel * 0.7f);
    }

    [TestMethod]
    public void Process_WithoutVoiceActivity_BelowMinimumDoesNotSetLevel()
    {
        var tracker = new AudioLevelTracker(DefaultSampleRate, minLevelDb: -40f);
        tracker.Process(GenerateTone(DefaultSampleRate, 1.0, 0.001f));

        Assert.IsFalse(tracker.HasLevel);
        Assert.AreEqual(0f, tracker.RmsLinear);
    }

    private static float[] GenerateTone(int sampleRate, double seconds, float amplitude)
    {
        var samples = new float[(int)(sampleRate * seconds)];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = amplitude * MathF.Sin(MathF.Tau * Frequency * i / sampleRate);
        }

        return samples;
    }

    private static void ProcessInChunks(AudioLevelTracker tracker, float[] samples, int chunkSize)
    {
        for (var position = 0; position < samples.Length; position += chunkSize)
        {
            tracker.Process(samples.AsSpan(position, Math.Min(chunkSize, samples.Length - position)));
        }
    }
}
