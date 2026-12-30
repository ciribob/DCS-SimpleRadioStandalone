using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Providers;

/// <summary>The stations and microphones that come with the client.</summary>
[TestClass]
public class StationProviderTests
{
    private static readonly string ClientFolder = Path.Combine(ThisFolder(), "../../../DCS-SR-Client");
    private static readonly StationProvider Stations = new(Path.Combine(ClientFolder, "Stations"));

    [TestMethod]
    [DataRow("FA-18C_hornet", "fa18", "mask-modern")]
    [DataRow("MiG-21Bis", "mig21", "throat")]
    [DataRow("UH-1H", "UH1", "boom", DisplayName = "upper and lower case don't matter")]
    [DataRow("JTAC-Operator", "", "handset", DisplayName = "a slot without a cockpit")]
    public void AStationIsFoundByUnitOrSound(string unit, string sound, string microphone)
    {
        Assert.AreEqual(microphone, Stations.GetStation(unit, sound).Microphone);
    }

    [TestMethod]
    [DataRow("EAM", "")]
    [DataRow("Some mod", "jet")]
    [DataRow(null, null)]
    public void AnUnknownStationChangesNothing(string unit, string sound)
    {
        var station = Stations.GetStation(unit, sound);
        Assert.IsNull(station);
        Assert.IsNull(Stations.CreateMicrophone(station, Constants.OutputWaveFormat));
    }

    [TestMethod]
    public void EveryCockpitWithAStationHasAMicrophoneThatWorks()
    {
        foreach (var path in Directory.EnumerateFiles(Path.Combine(ClientFolder, "AudioEffects/Ambient"), "*.json"))
        {
            var station = Stations.GetStation(null, Path.GetFileNameWithoutExtension(path));
            if (station == null) continue; // the sounds for unknown aircraft

            Assert.IsNotNull(Stations.CreateMicrophone(station, Constants.OutputWaveFormat), path);
        }
    }

    [TestMethod]
    public void AThroatMicrophoneIsDullerButPicksUpLessNoiseThanABoom()
    {
        var throat = Create("throat");
        var boom = Create("boom");

        Assert.IsLessThan(Gain(boom, voice: true, 4000) - 6f, Gain(throat, voice: true, 4000));

        // A helicopter study found about 10 dB: RTO-MP-HFM-123, paper 7.
        Assert.AreEqual(10f, Gain(boom, voice: false, 300) - Gain(throat, voice: false, 300), 1.5f);
    }

    [TestMethod]
    public void AModernMaskKeepsOutMoreHighNoiseThanAnOldOne()
    {
        Assert.IsLessThan(Gain(Create("mask-early"), voice: false, 2000) - 3f,
            Gain(Create("mask-modern"), voice: false, 2000));
        Assert.IsLessThan(Gain(Create("mask-carbon"), voice: false, 2000) - 3f,
            Gain(Create("mask-early"), voice: false, 2000));
    }

    [TestMethod]
    public void AStationCanBringItsOwnBackground()
    {
        Assert.IsNull(new Station("boom").Background);

        var background = new Station("handset", "control-room", 0.05f).Background;
        Assert.AreEqual("control-room", background.abType);
        Assert.AreEqual(0.05f, background.vol);
        Assert.IsTrue(background.engineOn);
    }

    [TestMethod]
    public void MissingOrBrokenFilesAreIgnored()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        Assert.IsNull(new StationProvider(folder).GetStation("UH-1H", "uh1"));

        Directory.CreateDirectory(Path.Combine(folder, "Microphones"));
        File.WriteAllText(Path.Combine(folder, "stations.json"), """{ "uh1": { "microphone": "broken" } }""");
        File.WriteAllText(Path.Combine(folder, "Microphones", "broken.json"), "{ }");
        var stations = new StationProvider(folder);
        Assert.IsNull(stations.CreateMicrophone(stations.GetStation("UH-1H", "uh1"), Constants.OutputWaveFormat));

        Directory.Delete(folder, true);
    }

    private static Microphone Create(string name) =>
        Stations.CreateMicrophone(new Station(name), Constants.OutputWaveFormat);

    /// <summary>In dB, for a quiet tone.</summary>
    private static float Gain(Microphone microphone, bool voice, float frequency)
    {
        var tone = Enumerable.Range(0, Constants.OUTPUT_SAMPLE_RATE)
            .Select(i => 0.01f * MathF.Sin(MathF.Tau * frequency * i / Constants.OUTPUT_SAMPLE_RATE)).ToArray();
        var before = Loudness(tone);
        (voice ? microphone.Voice : microphone.Background).Process(tone);
        return 20f * MathF.Log10(Loudness(tone) / before);

        static float Loudness(float[] sound) =>
            MathF.Sqrt(sound[(sound.Length / 2)..].Average(sample => sample * sample));
    }

    private static string ThisFolder([CallerFilePath] string path = null) => Path.GetDirectoryName(path);
}
