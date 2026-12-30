using System;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Cockpit;

[TestClass]
public class CockpitSoundGeneratorTests
{
    private const int SampleRate = 48000;
    private const float Silent = -150f;

    private static readonly CockpitState Cruise = new(Rpm: 100, Speed: 300, Open: 0);

    [TestMethod]
    public void NoiseHasTheLevelOfItsBand()
    {
        // each of the 29 bands has a 29th of the power
        var sound = Render(Model(engine: Noise(0)), Cruise);
        Assert.AreEqual(0, Level(sound), 1);
        foreach (var band in new[] { 200, 1000, 8000 })
            Assert.AreEqual(-14.6, Level(sound, band * 0.891, band * 1.122), 1.5, $"{band} Hz");
    }

    [TestMethod]
    public void TheEngineSetsTheLevel()
    {
        var model = new CockpitSoundModel
        {
            Version = 1,
            Engine =
            [
                new() { Rpm = 60, Noise = Noise(-30) },
                new() { Rpm = 100, Noise = Noise(-10) }
            ]
        };

        Assert.AreEqual(-30, Level(Render(model, Cruise with { Rpm = 60 })), 1.5);
        Assert.AreEqual(-20, Level(Render(model, Cruise with { Rpm = 80 })), 1.5);
        Assert.AreEqual(-10, Level(Render(model, Cruise)), 1.5);
        Assert.AreEqual(-42, Level(Render(model, Cruise with { Rpm = 30 })), 1.5, "starting: 12 dB less at half the speed");
        Assert.IsLessThan(-80, Level(Render(model, Cruise with { Rpm = 0 })));
    }

    [TestMethod]
    public void AirIsLouderWhenFaster()
    {
        var model = Model(engine: Noise(Silent), air: Noise(-20));
        Assert.AreEqual(-20, Level(Render(model, Cruise)), 1.5);
        Assert.AreEqual(-26, Level(Render(model, Cruise with { Speed = 150 })), 1.5);
        Assert.IsLessThan(-80, Level(Render(model, Cruise with { Speed = 0 })), "standing");
    }

    [TestMethod]
    public void AnOpenDoorChangesTheSound()
    {
        var model = Model(engine: Noise(-20), open: Enumerable.Repeat(6f, 29).ToArray());
        Assert.AreEqual(-14, Level(Render(model, Cruise with { Open = 1 })), 1.5);
    }

    [TestMethod]
    [DataRow(true, 500)]
    [DataRow(false, 1000)]
    public void OnlyTheWhineOfTheEngineFollowsIt(bool followsEngine, double expected)
    {
        var tone = new CockpitSoundModel.Tone { Frequency = 1000, Level = -20, FollowsEngine = followsEngine };
        var model = new CockpitSoundModel
        {
            Version = 1,
            Engine =
            [
                new() { Rpm = 50, Noise = Noise(Silent), Pitch = 0.5f },
                new() { Rpm = 100, Noise = Noise(Silent) }
            ],
            Tones = [tone]
        };

        var sound = Render(model, Cruise with { Rpm = 50 });
        Assert.AreEqual(-20, Level(sound, expected - 20, expected + 20), 0.5);
    }

    [TestMethod]
    public void TheRotorBeats()
    {
        // each blade is loud for a quarter of the time
        float[] loudness = [2, 0, 0, 0];
        var model = Model(engine: Noise(0),
            rotor: new() { Rate = 10, Loudness = [loudness, loudness, loudness, loudness] });
        var sound = Render(model, Cruise);

        // tenths of a second that follow each other look alike, half of one apart they don't
        double[] envelope = sound.Chunk(480).Select(part => part.Average(sample => (double)sample * sample)).ToArray();
        double[] average = Enumerable.Range(0, 10).Select(i => envelope.Where((_, n) => n % 10 == i).Average()).ToArray();
        Assert.IsGreaterThan(20 * average.Min(), average.Max());
    }

    [TestMethod]
    public void AChangeGlides()
    {
        var generator = new CockpitSoundGenerator(Model(engine: Noise(0), air: Noise(Silent)), SampleRate, 1);
        var buffer = new float[SampleRate / 10];
        generator.Read(buffer, Cruise with { Rpm = 0 });
        generator.Read(buffer, Cruise);
        Assert.IsLessThan(-10, Level(buffer), "not there yet");
        for (var i = 0; i < 40; i++) generator.Read(buffer, Cruise);
        Assert.AreEqual(0, Level(buffer), 3);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(480)]
    [DataRow(5000)]
    public void TheSizeOfTheReadsDoesNotMatter(int size)
    {
        var model = Model(engine: Noise(0));
        var expected = new float[10000];
        new CockpitSoundGenerator(model, SampleRate, 1).Read(expected, Cruise);

        var generator = new CockpitSoundGenerator(model, SampleRate, 1);
        var actual = new float[expected.Length];
        for (var i = 0; i < actual.Length; i += size)
            generator.Read(actual.AsSpan(i, Math.Min(size, actual.Length - i)), Cruise);

        CollectionAssert.AreEqual(expected, actual);
    }

    private static CockpitSoundModel Model(float[] engine, float[] air = null, float[] open = null,
        CockpitSoundModel.RotorBeat rotor = null)
    {
        return new CockpitSoundModel
        {
            Version = 1,
            Engine = [new() { Rpm = 100, Noise = engine }],
            Air = air == null ? null : new() { Speed = 300, Noise = air },
            Open = open,
            Rotor = rotor
        };
    }

    /// <summary>Equally loud in all bands, and this loud together.</summary>
    private static float[] Noise(float level)
    {
        var bands = CockpitSoundModel.BandFrequencies.Length;
        return Enumerable.Repeat(level - 10f * MathF.Log10(bands), bands).ToArray();
    }

    private static float[] Render(CockpitSoundModel model, CockpitState state)
    {
        var sound = new float[SampleRate * 8];
        new CockpitSoundGenerator(model, SampleRate, 1).Read(sound, state);
        return sound;
    }

    private static double Level(float[] sound)
    {
        return 10 * Math.Log10(sound.Average(sample => (double)sample * sample) + 1e-15);
    }

    /// <summary>The level between two frequencies.</summary>
    private static double Level(float[] sound, double from, double to)
    {
        const int size = 8192;
        double power = 0;
        var count = 0;
        for (var start = 0; start + size <= sound.Length; start += size, count++)
        {
            var bins = new NAudio.Dsp.Complex[size];
            for (var i = 0; i < size; i++)
                bins[i].X = sound[start + i] * (float)(0.5 - 0.5 * Math.Cos(Math.Tau * i / size));

            NAudio.Dsp.FastFourierTransform.FFT(true, 13, bins);
            for (var bin = (int)(from * size / SampleRate); bin <= to * size / SampleRate; bin++)
                power += 2 * (bins[bin].X * bins[bin].X + bins[bin].Y * bins[bin].Y) / 0.375;
        }

        return 10 * Math.Log10(power / count);
    }
}
