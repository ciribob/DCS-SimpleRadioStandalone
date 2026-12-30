using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.Receiving;
using SRS.Protocol.Player;
using SRS.Tests.Support;

namespace SRS.Audio.Tests;

/// <summary>How loud the cockpit of a sender is, compared with their voice.</summary>
[TestClass]
public class AmbientProviderTests
{
    [TestMethod]
    [DataRow(0.1f, 0.35f, 1f, 0.035)]
    [DataRow(0.02f, 0.35f, 1f, 0.007)]
    [DataRow(0.1f, 0.35f, 2f, 0.07, DisplayName = "louder in the settings")]
    [DataRow(0f, 0.35f, 1f, 0.0278, DisplayName = "nobody spoke yet: as with a usual voice")]
    [DataRow(0.1f, 0f, 1f, 0)]
    [DataRow(0.1f, float.NaN, 1f, 0)]
    public void ItIsAFractionOfTheVoice(float voice, float volume, float setting, double expected)
    {
        var loudness = Loudness(new Ambient { abType = "uh1", vol = volume }, voice, setting);
        Assert.AreEqual(expected, loudness, expected * 0.1 + 0.0001);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("no such cockpit")]
    public void SomeHaveNone(string type)
    {
        Assert.AreEqual(0, Loudness(new Ambient { abType = type, vol = 1 }, 0.1f, 1));
        Assert.AreEqual(0, Loudness(null, 0.1f, 1));
    }

    /// <summary>Something that isn't a number would silence the radio for good, as its filters remember it.</summary>
    [TestMethod]
    [DataRow(float.MaxValue)]
    [DataRow(float.PositiveInfinity)]
    public void AnyVolumeIsANumber(float volume)
    {
        Assert.IsLessThan(2, Loudness(new Ambient { abType = "uh1", vol = volume }, 0.1f, 1));
    }

    private static double Loudness(Ambient ambient, float voice, float setting)
    {
        var context = new TestAudioContext(new RadioEffectOptions { AmbientCockpitNoiseVolume = setting });
        var provider = new AmbientProvider(context);
        var heard = Enumerable.Range(0, 2000).SelectMany(_ =>
        {
            var audio = new float[480];
            provider.Render(ambient, voice, audio);
            return audio;
        });
        // it takes a moment to follow the voice
        return Math.Sqrt(heard.Skip(48000 * 8).Average(sample => (double)sample * sample));
    }
}
