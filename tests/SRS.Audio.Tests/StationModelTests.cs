using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Effects;
using SRS.Audio.RadioModels;
using SRS.Protocol;

namespace SRS.Audio.Tests;

[TestClass]
public class StationModelTests
{
    [TestMethod]
    public void Get_UnknownType_ReturnsModernJetFallback()
    {
        var factory = new StationModelFactory([]);
        var model = factory.Get("F16");

        Assert.AreEqual("f16", model.AmbientTrack);
        Assert.AreEqual(StationModel.DefaultAmbientReferenceDb, model.AmbientReferenceDb);

        var inputRms = 0.1f / MathF.Sqrt(2f);
        var low = ProcessSine(model.CreateVoicePreMicEffect(), 100f);
        var presence = ProcessSine(model.CreateVoicePreMicEffect(), 2800f);
        var high = ProcessSine(model.CreateVoicePreMicEffect(), 12000f);
        Assert.IsTrue(low < inputRms * 0.5f, $"Voice low end was not attenuated: {low}");
        Assert.IsTrue(presence > inputRms * 1.05f, $"Voice presence was not boosted: {presence}");
        Assert.IsTrue(high < inputRms * 0.6f, $"Voice high end was not attenuated: {high}");

        var ambLow = ProcessSine(model.CreateAmbientPreMicEffect(), 100f);
        var ambMid = ProcessSine(model.CreateAmbientPreMicEffect(), 1200f);
        var ambHigh = ProcessSine(model.CreateAmbientPreMicEffect(), 6000f);
        Assert.IsTrue(ambLow < inputRms * 0.7f, $"Ambient overall gain missing: {ambLow}");
        Assert.IsTrue(ambMid < ambLow * 0.6f, $"Ambient noise-cancelling cut missing: {ambMid}");
        Assert.IsTrue(ambHigh < ambLow * 0.5f, $"Ambient mask low-pass missing: {ambHigh}");
    }

    [TestMethod]
    public void Get_FromJson_ResolvesSeatOverridesAndEqualizer()
    {
        var folder = Directory.CreateTempSubdirectory("srs-stations-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "testjet.json"), """
            {
              "version": 1,
              "ambient": "base_ambient",
              "ambientReferenceDb": -6,
              "voicePreMic": {
                "$type": "chain",
                "effects": []
              },
              "ambientPreMic": {
                "$type": "equalizer",
                "bands": [
                  { "type": "highpass", "frequency": 40, "q": 0.707 },
                  { "type": "peaking", "frequency": 1200, "q": 0.7, "gainDb": -9 },
                  { "type": "lowpass", "frequency": 2500, "q": 0.707 }
                ]
              },
              "seats": {
                "5": {
                  "ambient": "seat_ambient",
                  "ambientReferenceDb": -4
                }
              }
            }
            """);

            var factory = new StationModelFactory([folder]);
            var baseModel = factory.Get("TESTJET", 0);
            var seatModel = factory.Get("testjet", 5);

            Assert.AreEqual("base_ambient", baseModel.AmbientTrack);
            Assert.AreEqual(-6f, baseModel.AmbientReferenceDb);
            Assert.AreEqual("seat_ambient", seatModel.AmbientTrack);
            Assert.AreEqual(-4f, seatModel.AmbientReferenceDb);

            var inputRms = 0.1f / MathF.Sqrt(2f);
            var low = ProcessSine(baseModel.CreateAmbientPreMicEffect(), 100f);
            var mid = ProcessSine(baseModel.CreateAmbientPreMicEffect(), 1200f);
            Assert.IsTrue(low < inputRms, $"Equalizer did not attenuate low end: {low}");
            Assert.IsTrue(mid < low * 0.6f, $"Equalizer peak cut did not apply: {mid}");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [TestMethod]
    public void Get_InvalidEqualizerBandType_SkipsFileAndFallsBack()
    {
        var folder = Directory.CreateTempSubdirectory("srs-stations-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "badjet.json"), """
            {
              "version": 1,
              "ambient": "bad_ambient",
              "ambientReferenceDb": -6,
              "ambientPreMic": {
                "$type": "equalizer",
                "bands": [
                  { "type": "peak", "frequency": 1200, "q": 0.7, "gainDb": -9 }
                ]
              }
            }
            """);

            var factory = new StationModelFactory([folder]);
            var model = factory.Get("badjet");

            Assert.AreEqual("badjet", model.AmbientTrack);
            Assert.AreEqual(StationModel.DefaultAmbientReferenceDb, model.AmbientReferenceDb);
            Assert.IsNotNull(model.CreateVoicePreMicEffect());
            Assert.IsNotNull(model.CreateAmbientPreMicEffect());
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [TestMethod]
    public void Get_InvalidSeatEqualizerBandType_SkipsFileAndFallsBack()
    {
        var folder = Directory.CreateTempSubdirectory("srs-stations-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "badseat.json"), """
            {
              "version": 1,
              "ambient": "seat_base",
              "seats": {
                "1": {
                  "ambient": "seat_override",
                  "voicePreMic": {
                    "$type": "equalizer",
                    "bands": [
                      { "type": "peak", "frequency": 1200, "q": 0.7, "gainDb": -9 }
                    ]
                  }
                }
              }
            }
            """);

            var factory = new StationModelFactory([folder]);
            var model = factory.Get("badseat", 1);

            Assert.AreEqual("badseat", model.AmbientTrack);
            Assert.AreEqual(StationModel.DefaultAmbientReferenceDb, model.AmbientReferenceDb);
            Assert.IsNotNull(model.CreateVoicePreMicEffect());
            Assert.IsNotNull(model.CreateAmbientPreMicEffect());
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>The names and seats come from other players: they can't fill the memory.</summary>
    [TestMethod]
    public void MadeUpCockpitsShareOneStation()
    {
        var factory = new StationModelFactory([]);
        Assert.AreSame(factory.Get("F-16", 1), factory.Get("f-16/", 2));
        for (var i = 0; i < 1000; i++) factory.Get($"cockpit{i}");
        Assert.AreSame(factory.Get("one"), factory.Get("another", 7));
        Assert.AreEqual("", factory.Get("one").AmbientTrack);
        Assert.AreEqual("f-16", factory.Get("f-16").AmbientTrack);
    }

    private static float ProcessSine(IAudioEffect effect, float frequency)
    {
        var sampleRate = Constants.OUTPUT_SAMPLE_RATE;
        const float amplitude = 0.1f;
        var samples = new float[sampleRate];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = amplitude * MathF.Sin(MathF.Tau * frequency * i / sampleRate);

        effect.Process(samples);

        var start = samples.Length / 2;
        var sum = 0d;
        for (var i = start; i < samples.Length; i++)
            sum += (double)samples[i] * samples[i];

        return (float)Math.Sqrt(sum / (samples.Length - start));
    }
}
