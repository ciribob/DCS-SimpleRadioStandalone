using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Models;

/// <summary>
/// A sound is generated from a model, and a model is made from a recording. So doing both must give the same model
/// back. The noise is random: the tolerances are far outside of what 60 repeats gave.
/// </summary>
[TestClass]
public class CockpitSoundModelTests
{
    private const int SampleRate = Constants.OUTPUT_SAMPLE_RATE;

    // Loudest at 160 Hz like a cockpit, 1 dB less for each band further away, and 0 dB in total.
    private static readonly float[] Noise =
        Enumerable.Range(0, 29).Select(band => -8.9f - Math.Abs(band - 8)).ToArray();

    [TestMethod]
    public void TheNoiseHasTheLevelsOfTheModel()
    {
        var sound = Generate(new CockpitSoundModel { Noise = Noise }, 20);
        Assert.AreEqual(1f, Loudness(sound), 0.1f);

        var measured = CockpitSoundAnalyser.Analyse(sound, SampleRate).Noise;
        for (var band = 4; band < Noise.Length; band++) // below 60 Hz the bands are too narrow to measure well
            Assert.AreEqual(Noise[band], measured[band], 1.5f, $"band {band}");
    }

    [TestMethod]
    public void TheTonesHaveTheirFrequencyAndLevel()
    {
        CockpitSoundModel.Tone[] tones = [new(440f, -15f), new(3100f, -25f)];
        var measured = CockpitSoundAnalyser.Analyse(
            Generate(new CockpitSoundModel { Noise = Noise, Tones = tones }, 20), SampleRate).Tones;

        Assert.HasCount(2, measured);
        for (var i = 0; i < tones.Length; i++)
        {
            Assert.AreEqual(tones[i].Frequency, measured[i].Frequency, 2f);
            Assert.AreEqual(tones[i].Level, measured[i].Level, 2f);
        }
    }

    [TestMethod]
    public void TheRotorBeatsAtItsOwnSpeed()
    {
        var beat = new CockpitSoundModel.RotorBeat(11.2f, [0.5f, 0.5f, 1.8f, 0.5f]);
        var sound = Generate(new CockpitSoundModel { Noise = Noise, Rotor = beat }, 20);

        var measured = CockpitSoundAnalyser.Analyse(sound, SampleRate, 10.5f).Rotor;
        Assert.AreEqual(beat.BladesPerSecond, measured.BladesPerSecond, 0.05f);
        Assert.IsGreaterThan(1.1f, Depth(measured));

        var atDoubleSpeed = CockpitSoundAnalyser.Analyse(sound, SampleRate, 22.4f).Rotor;
        Assert.IsLessThan(Depth(measured) * 0.8f, Depth(atDoubleSpeed));

        static float Depth(CockpitSoundModel.RotorBeat rotor) => rotor.Loudness.Max() - rotor.Loudness.Min();
    }

    [TestMethod]
    public void ItNeverRepeatsAndHasNoClicks()
    {
        var sound = Generate(new CockpitSoundModel { Noise = Noise }, 4);
        Assert.IsFalse(sound[..SampleRate].SequenceEqual(sound[SampleRate..(2 * SampleRate)]));

        // This noise is mostly low, so it moves little from one sample to the next, also between two blocks.
        var steps = sound.Skip(2048).Zip(sound.Skip(2049), (a, b) => MathF.Abs(a - b)).ToArray();
        Assert.IsLessThan(12f * steps.Average(), steps.Max());
    }

    [TestMethod]
    [DataRow("""{ }""", DisplayName = "without noise")]
    [DataRow("""{ "noise": [-10, -10] }""", DisplayName = "too few bands")]
    [DataRow("""{ "noise": NOISE, "tones": [null] }""")]
    [DataRow("""{ "noise": NOISE, "tones": null }""")]
    [DataRow("""{ "noise": NOISE, "tones": [{ "frequency": -5, "level": -10 }] }""")]
    [DataRow("""{ "noise": NOISE, "tones": [{ "frequency": 500, "level": 1e30 }] }""")]
    [DataRow("""{ "noise": NOISE, "rotor": { "bladesPerSecond": 11 } }""")]
    [DataRow("""{ "noise": NOISE, "rotor": { "bladesPerSecond": 0, "loudness": [1, 1] } }""")]
    public void AWrongModelIsRefused(string json)
    {
        json = json.Replace("NOISE", $"[{string.Join(",", Noise)}]");
        Assert.IsTrue(Refuses(json), json);

        static bool Refuses(string text)
        {
            try
            {
                CockpitSoundModel.FromJson(text);
                return false;
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException)
            {
                return true;
            }
        }
    }

    [TestMethod]
    public void EveryRecordingInSRSHasAModelOfTheRightLoudness()
    {
        var folder = Path.Combine(ThisFolder(), "../../../DCS-SR-Client/AudioEffects/Ambient");
        foreach (var path in Directory.EnumerateFiles(folder, "*.wav"))
        {
            var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            var model = CockpitSoundModel.FromJson(File.ReadAllText(Path.Combine(folder, $"{name}.json")));
            Assert.AreEqual(1f, Loudness(Generate(model, 5)), 0.25f, path);
        }
    }

    private static float[] Generate(CockpitSoundModel model, int seconds)
    {
        var sound = new float[SampleRate * seconds];
        var provider = model.ToSampleProvider(SampleRate);
        for (var i = 0; i < sound.Length; i += 1920) provider.Read(sound.AsSpan(i, 1920));

        return sound;
    }

    private static float Loudness(float[] sound) => MathF.Sqrt(sound.Average(sample => sample * sample));

    private static string ThisFolder([CallerFilePath] string path = null) => Path.GetDirectoryName(path);
}
