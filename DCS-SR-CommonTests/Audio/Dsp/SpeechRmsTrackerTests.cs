using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Dsp;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Dsp;

[TestClass]
public class SpeechRmsTrackerTests
{
    private const float Amplitude = 0.1f;
    private const float Frequency = 440f;
    private const int DefaultSampleRate = 48000;

    [TestMethod]
    public void Process_ConstantSine_ConvergesToExpectedRms()
    {
        var tracker = new SpeechRmsTracker(DefaultSampleRate);
        var samples = GenerateTone(DefaultSampleRate, 2.0, Amplitude);

        ProcessInChunks(tracker, samples, DefaultSampleRate / 25);

        var expectedRms = Amplitude / MathF.Sqrt(2f);
        Assert.AreEqual(expectedRms, tracker.RmsLinear, 0.01f);
    }

    [TestMethod]
    public void Process_IsIndependentOfBlockSize()
    {
        var samples = GenerateTone(DefaultSampleRate, 2.0, Amplitude);
        var wholeBlocks = new SpeechRmsTracker(DefaultSampleRate);
        var oddBlocks = new SpeechRmsTracker(DefaultSampleRate);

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
        var fullRate = new SpeechRmsTracker(DefaultSampleRate);
        var lowRate = new SpeechRmsTracker(lowSampleRate);

        ProcessInChunks(fullRate, GenerateTone(DefaultSampleRate, 2.0, Amplitude), DefaultSampleRate / 25);
        ProcessInChunks(lowRate, GenerateTone(lowSampleRate, 2.0, Amplitude), lowSampleRate / 25);

        Assert.AreEqual(fullRate.RmsDb, lowRate.RmsDb, 0.1f);
    }

    [TestMethod]
    public void Process_RisesQuicklyWhenSpeechStarts()
    {
        var tracker = new SpeechRmsTracker(DefaultSampleRate);
        var samples = GenerateTone(DefaultSampleRate, 0.1, Amplitude);

        tracker.Process(samples);

        var expectedRms = Amplitude / MathF.Sqrt(2f);
        Assert.IsTrue(tracker.RmsLinear > expectedRms * 0.8f,
            $"Speech level took too long to rise: {tracker.RmsLinear} vs {expectedRms}");
    }

    [TestMethod]
    public void Process_ReleasesSlowlyDuringPause()
    {
        var tracker = new SpeechRmsTracker(DefaultSampleRate);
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
        Assert.IsTrue(tracker.RmsLinear < speechLevel * 0.1f,
            $"Level did not release during long silence: {tracker.RmsLinear} vs {speechLevel}");
    }

    [TestMethod]
    public void Process_IgnoresBelowMinimumLevel()
    {
        var tracker = new SpeechRmsTracker(DefaultSampleRate, minLevelDb: -40f);
        var quiet = GenerateTone(DefaultSampleRate, 1.0, 0.001f);

        tracker.Process(quiet);

        Assert.AreEqual(0f, tracker.RmsLinear);
        Assert.AreEqual(-40f, tracker.RmsDb);
    }

    [TestMethod]
    public void Reset_ClearsTrackedLevel()
    {
        var tracker = new SpeechRmsTracker(DefaultSampleRate);
        tracker.Process(GenerateTone(DefaultSampleRate, 1.0, Amplitude));
        Assert.IsTrue(tracker.RmsLinear > 0f);

        tracker.Reset();

        Assert.AreEqual(0f, tracker.RmsLinear);
        Assert.AreEqual(-60f, tracker.RmsDb);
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

    private static void ProcessInChunks(SpeechRmsTracker tracker, float[] samples, int chunkSize)
    {
        for (var position = 0; position < samples.Length; position += chunkSize)
        {
            tracker.Process(samples.AsSpan(position, Math.Min(chunkSize, samples.Length - position)));
        }
    }
}
