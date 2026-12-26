using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;
using SRS.Audio.Effects;
using SRS.Protocol;

namespace SRS.Audio.Tests.Effects;

[TestClass]
public class EmptyToneTests
{
    [TestMethod]
    [Timeout(10000)]
    public void AToneWithoutSoundIsOff() // was known bug #214
    {
        var folder = Directory.CreateTempSubdirectory("srs-tone-");
        try
        {
            var file = Path.Combine(folder.FullName, "NATO_TONE.wav");
            new WaveFileWriter(file, new WaveFormat(Constants.OUTPUT_SAMPLE_RATE, 16, 1)).Dispose();
            var tone = new CachedAudioEffect(CachedAudioEffect.AudioEffectTypes.NATO_TONE, "NATO_TONE.wav", file, null);
            Assert.IsFalse(tone.Loaded);
            Assert.IsNull(tone.AudioEffectFloat);
            Assert.AreEqual(0, tone.RMS);
            Assert.IsFalse(new CachedEffectProvider(tone).Active);
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
