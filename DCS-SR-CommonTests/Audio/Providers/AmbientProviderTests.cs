using System;
using System.IO;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Providers;

/// <summary>The cockpit sound behind a voice, for senders of any version.</summary>
[TestClass]
public class AmbientProviderTests
{
    private const float VoiceRms = 0.1f;

    [ClassInitialize]
    public static void WriteSounds(TestContext context)
    {
        var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AudioEffects", "Ambient");
        Directory.CreateDirectory(folder);
        foreach (var name in new[] { "test-both", "test-recorded", "test-broken" })
        {
            using var writer = new WaveFileWriter(Path.Combine(folder, $"{name}.wav"),
                new WaveFormat(Constants.OUTPUT_SAMPLE_RATE, 16, 1));
            for (var i = 0; i < Constants.OUTPUT_SAMPLE_RATE; i++) writer.WriteSample(i % 100 < 50 ? 0.5f : -0.5f);
        }

        var model = new CockpitSoundModel { Noise = Enumerable.Repeat(-14.6f, 29).ToArray() };
        File.WriteAllText(Path.Combine(folder, "test-both.json"), model.ToJson());
        File.WriteAllText(Path.Combine(folder, "test-broken.json"), """{ "noise": [1, 2] }""");
        CachedAudioEffectProvider.Instance.LoadEffects();
    }

    [TestMethod]
    [DataRow("test-both", true)]
    [DataRow("test-recorded", false, DisplayName = "nobody made a model of that cockpit")]
    [DataRow("test-broken", false, DisplayName = "the model can't be read")]
    public void TheRecordingIsTheFallback(string type, bool generated)
    {
        var sound = Render(new Ambient { abType = type, vol = 0.15f });

        // the recording switches between two values
        Assert.AreEqual(generated, sound.Select(sample => MathF.Round(sample, 3)).Distinct().Count() > 4);
        Assert.AreEqual(0.15f * VoiceRms, Loudness(sound), 0.003f);
    }

    [TestMethod]
    [DataRow("test-unknown", 0.15f, null, DisplayName = "no sound of that name")]
    [DataRow("", 0.15f, null)]
    [DataRow(null, 0.15f, null)]
    [DataRow("test-both", 0f, null, DisplayName = "an older version with the engine off")]
    [DataRow("test-both", 0.15f, false, DisplayName = "the engine is off")]
    [DataRow("test-both", 0f, true, DisplayName = "the script wants it silent")]
    public void ItIsSilent(string type, float volume, bool? engineOn)
    {
        Assert.AreEqual(0f, Loudness(Render(new Ambient { abType = type, vol = volume, engineOn = engineOn })));
    }

    [TestMethod]
    [DataRow(0.15f, null, false)]
    [DataRow(0.2f, null, false)]
    [DataRow(0.3f, null, true, DisplayName = "an older version with it open")]
    [DataRow(0.35f, null, true)]
    [DataRow(0.15f, true, true)]
    [DataRow(0.35f, false, false, DisplayName = "what the sender says counts more than the volume")]
    public void AnOpenCanopyIsBrighter(float volume, bool? open, bool brighter)
    {
        var closed = Brightness(Render(new Ambient { abType = "test-both", vol = 0.15f, open = false }));
        var sound = Brightness(Render(new Ambient { abType = "test-both", vol = volume, open = open }));

        Assert.AreEqual(brighter ? 1.55f : 1f, sound / closed, 0.1f);
    }

    [TestMethod]
    public void TheEngineCanStopAndStart()
    {
        using var provider = new AmbientProvider(Constants.OutputWaveFormat);
        float[] Next(bool engineOn) =>
            Render(new Ambient { abType = "test-both", vol = 0.15f, engineOn = engineOn }, provider);

        Assert.AreEqual(0f, Loudness(Next(false)));
        Assert.AreEqual(0.15f * VoiceRms, Loudness(Next(true)), 0.003f);
        Assert.AreEqual(0f, Loudness(Next(false)));
        Assert.AreEqual(0.15f * VoiceRms, Loudness(Next(true)), 0.003f);
    }

    private static float[] Render(Ambient ambient, AmbientProvider provider = null)
    {
        using var own = provider == null ? new AmbientProvider(Constants.OutputWaveFormat) : null;
        var sound = new float[Constants.OUTPUT_SAMPLE_RATE * 4];
        for (var i = 0; i < sound.Length; i += 1920) (provider ?? own).Render(ambient, VoiceRms, sound.AsSpan(i, 1920));

        return sound[(Constants.OUTPUT_SAMPLE_RATE * 2)..]; // after the volume has settled
    }

    private static float Loudness(float[] sound) => MathF.Sqrt(sound.Average(sample => sample * sample));

    /// <summary>How much it changes from one sample to the next, whatever its loudness.</summary>
    private static float Brightness(float[] sound) =>
        Loudness(sound.Zip(sound.Skip(1), (a, b) => b - a).ToArray()) / Loudness(sound);
}
