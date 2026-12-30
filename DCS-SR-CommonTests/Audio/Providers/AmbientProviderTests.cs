using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Cockpit;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Providers;

/// <summary>Senders of any version are heard: generated if they say what the engine does, otherwise recorded.</summary>
[TestClass]
public class AmbientProviderTests
{
    private const float VoiceRms = 0.1f;

    [ClassInitialize]
    public static void WriteSounds(TestContext context)
    {
        var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AudioEffects", "Ambient");
        Directory.CreateDirectory(folder);
        WriteRecording(Path.Combine(folder, "test-both.wav"));
        WriteRecording(Path.Combine(folder, "test-recorded.wav"));
        WriteRecording(Path.Combine(folder, "test-broken.wav"));
        File.WriteAllText(Path.Combine(folder, "test-broken.json"), "{ \"version\": 1 }");

        var silent = CockpitSoundModel.BandFrequencies.Select(_ => -15f).ToArray();
        File.WriteAllText(Path.Combine(folder, "test-both.json"), JsonSerializer.Serialize(
            new { version = 1, engine = new[] { new { rpm = 100, noise = silent } } }));
    }

    [TestMethod]
    [DataRow("test-both", 100f, true)]
    [DataRow("test-both", null, false, DisplayName = "an older version sent it")]
    [DataRow("test-recorded", 100f, false, DisplayName = "nobody made a model of that cockpit")]
    [DataRow("test-broken", 100f, false, DisplayName = "the model can't be read")]
    public void TheRecordingIsTheFallback(string type, float? rpm, bool generated)
    {
        var sound = Render(new Ambient { abType = type, vol = 0.5f, rpm = rpm });

        // the recording switches between two values
        Assert.AreEqual(generated, sound.Select(sample => MathF.Round(sample, 3)).Distinct().Count() > 2);
        Assert.AreEqual(0.5f * VoiceRms, MathF.Sqrt(sound.Average(sample => sample * sample)), 0.01f);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(null)]
    [DataRow("test-unknown")]
    public void WithoutEitherItIsSilent(string type)
    {
        Assert.IsTrue(Render(new Ambient { abType = type, vol = 0.5f, rpm = 100 }).All(sample => sample == 0f));
    }

    [TestMethod]
    [DataRow(float.MaxValue, float.MaxValue)]
    [DataRow(float.MinValue, float.MinValue)]
    [DataRow(12.34f, 0.5f)]
    public void OddValuesFromOthersDoNoHarm(float rpm, float speed)
    {
        var sound = Render(new Ambient { abType = "test-both", vol = 0.5f, rpm = rpm, speed = speed, open = true });
        Assert.IsTrue(sound.All(sample => MathF.Abs(sample) < 1f));
    }

    [TestMethod]
    public void EveryModelThatComesWithSRSCanBeRead()
    {
        var folder = Path.Combine(ThisFolder(), "../../../DCS-SR-Client/AudioEffects/Ambient");
        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            var model = CockpitSoundModel.Load(file);
            var generator = new CockpitSoundGenerator(model, Constants.OUTPUT_SAMPLE_RATE, 1);
            Assert.IsTrue(File.Exists(Path.ChangeExtension(file, ".wav")), $"{file} has no recording to fall back to");

            var cruise = new float[Constants.OUTPUT_SAMPLE_RATE * 5];
            generator.Read(cruise, new CockpitState(model.Engine[^1].Rpm, model.Air?.Speed ?? 0f, 0));
            Assert.AreEqual(1f, MathF.Sqrt(cruise.Average(sample => sample * sample)), 0.5f, file);
        }
    }

    private static float[] Render(Ambient ambient)
    {
        using var provider = new AmbientProvider(Constants.OutputWaveFormat);
        var sound = new float[Constants.OUTPUT_SAMPLE_RATE * 6];
        for (var i = 0; i < sound.Length; i += 1920) provider.Render(ambient, VoiceRms, sound.AsSpan(i, 1920));

        return sound[(Constants.OUTPUT_SAMPLE_RATE * 2)..]; // after the volume has settled
    }

    private static void WriteRecording(string path)
    {
        using var writer = new WaveFileWriter(path, new WaveFormat(Constants.OUTPUT_SAMPLE_RATE, 16, 1));
        for (var i = 0; i < Constants.OUTPUT_SAMPLE_RATE; i++) writer.WriteSample(i % 100 < 50 ? 0.5f : -0.5f);
    }

    private static string ThisFolder([CallerFilePath] string path = null) => Path.GetDirectoryName(path);
}
